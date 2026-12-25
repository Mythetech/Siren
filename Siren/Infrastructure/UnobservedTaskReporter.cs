using Microsoft.Extensions.Logging;

namespace Siren.Infrastructure;

/// <summary>
/// Logs the exceptions of tasks nothing awaited, which is where Blazor leaves an error from disposing a component.
/// </summary>
public sealed class UnobservedTaskReporter(ILogger<UnobservedTaskReporter> logger)
{
    public void Attach() => TaskScheduler.UnobservedTaskException += Report;

    public void Report(object? sender, UnobservedTaskExceptionEventArgs e) =>
        logger.LogError(e.Exception, "A task failed and nothing awaited it");
}
