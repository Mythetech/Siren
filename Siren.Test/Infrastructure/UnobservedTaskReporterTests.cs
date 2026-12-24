using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using Siren.Infrastructure;

namespace Siren.Test.Infrastructure;

public class UnobservedTaskReporterTests
{
    [Fact(DisplayName = "The exception of a task nothing awaited is logged as an error")]
    public void Report_LogsTheException()
    {
        var logger = Substitute.For<ILogger<UnobservedTaskReporter>>();
        var failure = new AggregateException(new InvalidOperationException("The component failed"));

        new UnobservedTaskReporter(logger).Report(null, new UnobservedTaskExceptionEventArgs(failure));

        logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .ShouldHaveSingleItem()
            .GetArguments().ShouldSatisfyAllConditions(
                arguments => arguments[0].ShouldBe(LogLevel.Error),
                arguments => arguments[3].ShouldBe(failure));
    }
}
