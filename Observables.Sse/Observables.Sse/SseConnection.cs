using System.Net.Http;

namespace Observables.Sse;

/// <summary>Binds an <see cref="HttpClient"/> to an SSE endpoint for generated proxies.</summary>
public sealed class SseConnection
{
    /// <summary>Default per-line cap (1 MiB). Exceeding it fails the event.</summary>
    public const int DefaultMaxLineBytes = 1_048_576;

    /// <summary>Default reassembled-event cap (1 MiB). Exceeding it fails the event.</summary>
    public const int DefaultMaxEventBytes = 1_048_576;

    public SseConnection(HttpClient httpClient, Uri endpoint)
        : this(httpClient, endpoint, DefaultMaxLineBytes, DefaultMaxEventBytes)
    {
    }

    /// <summary>Binds an HTTP client, endpoint, and line/event size caps.</summary>
    public SseConnection(HttpClient httpClient, Uri endpoint, int maxLineBytes, int maxEventBytes)
        : this(httpClient, endpoint, maxLineBytes, maxEventBytes, new SseConnectionOptions())
    {
    }

    /// <summary>Binds an HTTP client and endpoint with request and reconnection options.</summary>
    public SseConnection(HttpClient httpClient, Uri endpoint, SseConnectionOptions options)
        : this(httpClient, endpoint, DefaultMaxLineBytes, DefaultMaxEventBytes, options)
    {
    }

    /// <summary>Binds an HTTP client and endpoint with options and custom line/event size caps.</summary>
    public SseConnection(HttpClient httpClient, Uri endpoint, int maxLineBytes, int maxEventBytes, SseConnectionOptions options)
    {
        HttpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (options.ReconnectDelay.TotalMilliseconds < 1 ||
            options.MaxReconnectDelay < options.ReconnectDelay ||
            options.MaxReconnectDelay.TotalMilliseconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "SSE reconnect delays must be ordered and between 1 and Int32.MaxValue milliseconds.");
        }

        MaxLineBytes = maxLineBytes;
        MaxEventBytes = maxEventBytes;
        AutoReconnect = options.AutoReconnect;
        ReconnectDelayMilliseconds = (int)options.ReconnectDelay.TotalMilliseconds;
        MaxReconnectDelayMilliseconds = (int)options.MaxReconnectDelay.TotalMilliseconds;
        RequestHeaders = options.RequestHeaders?.ToArray() ?? [];
        if (RequestHeaders.Any(static header =>
                string.Equals(header.Key, "Accept", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(header.Key, "Last-Event-ID", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("SSE manages the Accept and Last-Event-ID headers.", nameof(options));
        }

        if (options.ShareConnection)
        {
            SharedStream = new SseSharedStream(this);
        }
    }

    /// <summary>The HTTP client used to open the <c>text/event-stream</c> connection.</summary>
    public HttpClient HttpClient { get; }

    /// <summary>The SSE endpoint URI.</summary>
    public Uri Endpoint { get; }

    /// <summary>Maximum UTF-8 size of one SSE line, excluding the terminator. A non-positive value fails the subscription.</summary>
    public int MaxLineBytes { get; }

    /// <summary>Maximum UTF-8 size of one reassembled SSE event. A non-positive value fails the subscription.</summary>
    public int MaxEventBytes { get; }

    internal bool AutoReconnect { get; }
    internal int ReconnectDelayMilliseconds { get; }
    internal int MaxReconnectDelayMilliseconds { get; }
    internal KeyValuePair<string, string>[] RequestHeaders { get; }
    internal SseSharedStream? SharedStream { get; }
}
