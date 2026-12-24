using Microsoft.JSInterop;
using Mythetech.Framework.Infrastructure.Guards;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Siren.Smoke;

namespace Siren.Test.Smoke;

public class EditorScriptsSmokeCheckTests
{
    private readonly IJsGuardService _guards = Substitute.For<IJsGuardService>();
    private readonly IJSRuntime _js = Substitute.For<IJSRuntime>();

    public EditorScriptsSmokeCheckTests()
    {
        MonacoLoads(true);
        _js.InvokeAsync<IJSObjectReference>("import", Arg.Any<CancellationToken>(), Arg.Any<object?[]?>())
            .Returns(Substitute.For<IJSObjectReference>());
    }

    private void MonacoLoads(bool loads) =>
        _guards.WaitForReadyAsync(_js, "monaco", Arg.Any<TimeSpan?>()).Returns(loads);

    private Task RunAsync() => new EditorScriptsSmokeCheck(_guards, _js).RunAsync(CancellationToken.None);

    [Fact(DisplayName = "Passes when Monaco and the diff view's module both load")]
    public async Task BothLoad_Passes() => await RunAsync();

    [Fact(DisplayName = "Fails when Monaco does not load")]
    public async Task MonacoMissing_Fails()
    {
        MonacoLoads(false);

        (await Should.ThrowAsync<InvalidOperationException>(RunAsync)).Message.ShouldContain("Monaco");
    }

    [Fact(DisplayName = "Fails when the diff view's module does not import")]
    public async Task DiffModuleMissing_Fails()
    {
        _js.InvokeAsync<IJSObjectReference>("import", Arg.Any<CancellationToken>(), Arg.Any<object?[]?>())
            .ThrowsAsync(new JSException("Importing a module script failed."));

        (await Should.ThrowAsync<InvalidOperationException>(RunAsync)).Message.ShouldContain("diff view");
    }
}
