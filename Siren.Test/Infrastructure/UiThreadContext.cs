namespace Siren.Test.Infrastructure;

/// <summary>
/// Runs work posted from its own thread at once and queues work from any other, as the app's UI thread does.
/// </summary>
internal sealed class UiThreadContext : SynchronizationContext, IDisposable
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly SynchronizationContext? _previous = Current;

    public UiThreadContext() => SetSynchronizationContext(this);

    public override void Post(SendOrPostCallback d, object? state)
    {
        if (Environment.CurrentManagedThreadId == _thread)
            d(state);
        else
            ThreadPool.QueueUserWorkItem(_ => d(state));
    }

    public override SynchronizationContext CreateCopy() => this;

    public void Dispose() => SetSynchronizationContext(_previous);
}
