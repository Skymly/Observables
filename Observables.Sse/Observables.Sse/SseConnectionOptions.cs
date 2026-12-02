namespace Observables.Sse;

/// <summary>Configures reconnection, request headers, and stream sharing for an SSE connection.</summary>
public sealed class SseConnectionOptions
{
    /// <summary>Reconnects after EOF or a network interruption. HTTP 204 ends the subscription.</summary>
    public bool AutoReconnect { get; set; }

    /// <summary>Shares one stream among simultaneous subscriptions using the same connection instance.</summary>
    public bool ShareConnection { get; set; }

    /// <summary>Gets or sets the delay before the first reconnect attempt. The default is three seconds.</summary>
    public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Gets or sets the maximum reconnect delay. The default is thirty seconds.</summary>
    public TimeSpan MaxReconnectDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets the headers sent with each request. The connection owns Accept and Last-Event-ID.</summary>
    public IReadOnlyDictionary<string, string>? RequestHeaders { get; set; }
}
