using System.Net;
using System.Net.Http;
using System.Text;

namespace Observables.Sse.Tests;

public sealed class SseResilienceTests
{
    static readonly Uri Endpoint = new("https://sse.example.com/stream");

    [Fact]
    public async Task Reconnect_resumes_after_id_only_block_and_resets_empty_id()
    {
        var requests = new List<(string? LastId, string Header)>();
        using var client = new HttpClient(new Handler((request, _) =>
        {
            requests.Add((
                request.Headers.TryGetValues("Last-Event-ID", out var ids) ? Assert.Single(ids) : null,
                Assert.Single(request.Headers.GetValues("X-Region"))));
            return Task.FromResult(requests.Count switch
            {
                1 => EventStream("retry: 1\nid: first\ndata: one\n\nid: resume\n\nid: partial"),
                2 => EventStream("id:\nid: ignor\0e\ndata: two\n\n"),
                _ => new HttpResponseMessage(HttpStatusCode.NoContent)
            });
        }));

        var headers = new Dictionary<string, string> { ["X-Region"] = "test" };
        var connection = new SseConnection(client, Endpoint, new SseConnectionOptions
        {
            AutoReconnect = true,
            ReconnectDelay = TimeSpan.FromSeconds(10),
            RequestHeaders = headers,
        });
        headers["X-Region"] = "changed";
        var values = new List<string>();
        bool completed = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));

        await SseProtocol.SubscribeAsync<string>(connection, "message", values.Add, () => completed = true, deadline.Token);

        Assert.Equal(["one", "two"], values);
        Assert.Equal([(null, "test"), ("resume", "test"), (null, "test")], requests);
        Assert.True(completed);
    }

    [Fact]
    public async Task Reconnect_retries_network_failure_and_reports_http_error()
    {
        int requests = 0;
        using var client = new HttpClient(new Handler((_, _) =>
        {
            if (++requests == 1)
            {
                throw new HttpRequestException("connection reset");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        }));
        var connection = new SseConnection(client, Endpoint, new SseConnectionOptions
        {
            AutoReconnect = true,
            ReconnectDelay = TimeSpan.FromMilliseconds(1),
        });

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => SseProtocol.SubscribeAsync<string>(
            connection, "message", _ => { }, () => { }, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.Forbidden, error.StatusCode);
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task Cancellation_stops_reconnect_during_backoff()
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0;
        using var client = new HttpClient(new Handler((_, _) =>
        {
            Interlocked.Increment(ref attempts);
            first.TrySetResult();
            throw new HttpRequestException("connection interrupted");
        }));
        var connection = new SseConnection(client, Endpoint, new SseConnectionOptions
        {
            AutoReconnect = true,
            ReconnectDelay = TimeSpan.FromSeconds(30),
        });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var pump = SseProtocol.SubscribeAsync<string>(connection, "message",
            _ => Assert.Fail("Unexpected event"), () => Assert.Fail("Unexpected completion"), stop.Token);
        await first.Task.WaitAsync(TimeSpan.FromSeconds(5), stop.Token);
        stop.Cancel();

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            pump.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task Shared_stream_routes_events_and_keeps_other_subscriptions_after_payload_failure()
    {
        int requests = 0;
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = new HttpClient(new Handler(async (_, cancellationToken) =>
        {
            Interlocked.Increment(ref requests);
            await send.Task.WaitAsync(cancellationToken);
            return EventStream("event: numbers\ndata: invalid-json\n\nevent: words\ndata: hello\n\n");
        }));
        var connection = new SseConnection(client, Endpoint, new SseConnectionOptions { ShareConnection = true });
        var values = new List<string>();
        var token = TestContext.Current.CancellationToken;
        var numbers = SseProtocol.SubscribeAsync<int>(connection, "numbers", _ => { }, () => { }, token);
        var words = SseProtocol.SubscribeAsync<string>(connection, "words", values.Add, () => { }, token);

        send.SetResult();

        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => numbers);
        await words.WaitAsync(TimeSpan.FromSeconds(3), token);
        Assert.Equal("hello", Assert.Single(values));
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task Shared_stream_cancellation_leaves_remaining_subscriber_connected()
    {
        int requests = 0;
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = new HttpClient(new Handler(async (_, cancellationToken) =>
        {
            Interlocked.Increment(ref requests);
            await send.Task.WaitAsync(cancellationToken);
            return EventStream("data: hello\n\n");
        }));
        var connection = new SseConnection(client, Endpoint, new SseConnectionOptions { ShareConnection = true });
        var values = new List<string>();
        using var stopOne = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var stopped = SseProtocol.SubscribeAsync<string>(connection, "message", _ => { }, () => { }, stopOne.Token);
        var active = SseProtocol.SubscribeAsync<string>(
            connection, "message", values.Add, () => { }, TestContext.Current.CancellationToken);

        stopOne.Cancel();
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => stopped);
        send.SetResult();
        await active.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

        Assert.Equal(stopOne.Token, error.CancellationToken);
        Assert.Equal("hello", Assert.Single(values));
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task Shared_stream_closes_before_opening_a_replacement_connection()
    {
        var token = TestContext.Current.CancellationToken;
        int requests = 0;
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowClose = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = new HttpClient(new Handler(async (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref requests) == 1)
            {
                opened.SetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                finally
                {
                    await allowClose.Task.WaitAsync(token);
                    closed.SetResult();
                }
            }

            Assert.True(closed.Task.IsCompletedSuccessfully);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }));
        var connection = new SseConnection(client, Endpoint, new SseConnectionOptions { ShareConnection = true });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var first = SseProtocol.SubscribeAsync<string>(connection, "message", _ => { }, () => { }, stop.Token);
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(3), token);

        stop.Cancel();
        try
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() => first);
            var next = SseProtocol.SubscribeAsync<string>(connection, "message", _ => { }, () => { }, token);
            allowClose.TrySetResult();
            await next.WaitAsync(TimeSpan.FromSeconds(3), token);
        }
        finally
        {
            allowClose.TrySetResult();
        }

        Assert.Equal(2, requests);
    }

    static HttpResponseMessage EventStream(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "text/event-stream"),
    };

    sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}
