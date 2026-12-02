using System.Net;
using System.Text;

namespace Observables.NuGetSmoke.Sse;

internal sealed class ResumingFeedHandler : HttpMessageHandler
{
    public int Attempts { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Attempts++;
        if (request.Headers.GetValues("X-Feed").Single() != "prices")
        {
            throw new InvalidOperationException("Missing feed header.");
        }

        var cursor = request.Headers.TryGetValues("Last-Event-ID", out var ids) ? ids.Single() : null;
        var response = (Attempts, cursor) switch
        {
            (1, null) => EventStream("retry: 1\nid: a\nevent: price\ndata: 100\n\n"),
            (2, "a") => EventStream("id: b\nevent: price\ndata: 101\n\n"),
            (3, "b") => new HttpResponseMessage(HttpStatusCode.NoContent),
            _ => throw new InvalidOperationException("Unexpected SSE resume cursor."),
        };
        return Task.FromResult(response);
    }

    static HttpResponseMessage EventStream(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "text/event-stream"),
    };
}
