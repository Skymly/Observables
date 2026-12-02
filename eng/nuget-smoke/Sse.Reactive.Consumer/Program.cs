using Observables.NuGetSmoke.Sse;
using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using Observables.Sse;

namespace Observables.NuGetSmoke.Sse.Reactive;

[Sse]
public interface ISmokeFeed
{
    [SseEvent("price")]
    IObservable<string> Prices { get; }

    [SseEvent]
    IObservable<string> Messages { get; }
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
        var prices = await feed.Prices.ToArray().ToTask(deadline.Token);
        if (!prices.SequenceEqual(["100", "101"]) || handler.Attempts != 3)
        {
            throw new InvalidOperationException("The packaged SSE proxy did not resume and complete.");
        }

        Console.WriteLine("Observables.Sse.Reactive consumer smoke OK");
    }
}
