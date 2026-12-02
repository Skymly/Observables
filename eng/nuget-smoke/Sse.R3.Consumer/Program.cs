using Observables.NuGetSmoke.Sse;
using Observables.Sse;
using R3;

namespace Observables.NuGetSmoke.Sse.R3;

[Sse]
public interface ISmokeFeed
{
    [SseEvent("price")]
    Observable<string> Prices { get; }

    [SseEvent]
    Observable<string> Messages { get; }
}

public static class Program
{
    public static async Task Main()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var handler = new ResumingFeedHandler();
        using var http = new HttpClient(handler);
        var connection = new SseConnection(http, new Uri("https://example.invalid/events"), new SseConnectionOptions
        {
            AutoReconnect = true,
            ShareConnection = true,
            RequestHeaders = new Dictionary<string, string> { ["X-Feed"] = "prices" },
        });
        var feed = SseService.For<ISmokeFeed>(connection);
        var prices = await feed.Prices.ToArrayAsync(deadline.Token);
        if (!prices.SequenceEqual(["100", "101"]) || handler.Attempts != 3)
        {
            throw new InvalidOperationException("The packaged SSE proxy did not resume and complete.");
        }

        Console.WriteLine("Observables.Sse.R3 consumer smoke OK");
    }
}
