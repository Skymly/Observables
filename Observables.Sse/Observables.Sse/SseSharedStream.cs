namespace Observables.Sse;

internal sealed class SseSharedStream(SseConnection connection)
{
    readonly object gate = new();
    Session? current;
    Task previous = Task.CompletedTask;

    public async Task SubscribeAsync(string eventName, Action<SseEvent> onEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var listener = new Listener(eventName, onEvent);
        Session session;

        lock (gate)
        {
            if (current is { } running)
            {
                session = running;
                session.Listeners.Add(listener);
            }
            else
            {
                session = new Session();
                session.Listeners.Add(listener);
                current = session;

                Task predecessor = previous;
                previous = Task.Run(() => RunAsync(session, predecessor));
            }
        }

        using var cancellation = cancellationToken.Register(
            static state => ((Listener)state!).Completion.TrySetCanceled(), listener);
        try
        {
            await listener.Completion.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (gate)
            {
                session.Listeners.Remove(listener);
                if (session == current && session.Listeners.Count == 0)
                {
                    current = null;
                    session.Stop.Cancel();
                }
            }
        }
    }

    async Task RunAsync(Session session, Task predecessor)
    {
        Exception? failure = null;
        try
        {
            // Wait for the old HTTP stream to close before opening the next generation.
            await predecessor.ConfigureAwait(false);
            await SseProtocol.RunStreamAsync(connection, item => Dispatch(session, item), session.Stop.Token)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        finally
        {
            Listener[] remaining;
            lock (gate)
            {
                if (session == current)
                {
                    current = null;
                }

                remaining = session.Listeners.ToArray();
                session.Stop.Dispose();
            }

            foreach (Listener listener in remaining)
            {
                if (failure is null)
                {
                    listener.Completion.TrySetResult(true);
                }
                else
                {
                    listener.Completion.TrySetException(failure);
                }
            }
        }
    }

    void Dispatch(Session session, SseEvent item)
    {
        Listener[] listeners;
        lock (gate)
        {
            listeners = session.Listeners.ToArray();
        }

        foreach (Listener listener in listeners)
        {
            if (!string.Equals(listener.EventName, item.EventName, StringComparison.Ordinal) ||
                listener.Completion.Task.IsCompleted)
            {
                continue;
            }

            try
            {
                listener.OnEvent(item);
            }
            catch (Exception exception)
            {
                listener.Completion.TrySetException(exception);
            }
        }
    }

    sealed class Session
    {
        public CancellationTokenSource Stop { get; } = new();
        public List<Listener> Listeners { get; } = [];
    }

    sealed class Listener(string eventName, Action<SseEvent> onEvent)
    {
        public string EventName { get; } = eventName;
        public Action<SseEvent> OnEvent { get; } = onEvent;
        public TaskCompletionSource<bool> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
