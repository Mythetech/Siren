namespace Siren.Test.Infrastructure;

/// <summary>
/// Runs work posted from its own thread at once and queues work from any other, as the app's UI thread does.
/// </summary>
internal sealed class UiThreadContext : SynchronizationContext, IDisposable
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly SynchronizationContext? _previous = Current;
    private volatile bool _left;

    public UiThreadContext() => SetSynchronizationContext(this);

    public override void Post(SendOrPostCallback d, object? state)
    {
        if (_left || Environment.CurrentManagedThreadId != _thread)
        {
            ThreadPool.QueueUserWorkItem(_ => d(state));
            return;
        }

        var current = Current;
        SetSynchronizationContext(this);
        d(state);
        SetSynchronizationContext(current);
    }

    public override SynchronizationContext CreateCopy() => this;

    // From here on the thread can be given pool work, which the app's UI thread never runs
    public void Dispose()
    {
        _left = true;
        SetSynchronizationContext(_previous);
    }
}
