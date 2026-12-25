using Microsoft.JSInterop;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Siren.Smoke;

namespace Siren.Test.Smoke;

public class EditorScriptsSmokeCheckTests
{
    private readonly IJSRuntime _js = Substitute.For<IJSRuntime>();

    private Task RunAsync() => new EditorScriptsSmokeCheck(_js).RunAsync(CancellationToken.None);

    [Fact(DisplayName = "Passes when the editor's module loads")]
    public async Task ModuleLoads_Passes()
    {
        _js.InvokeAsync<IJSObjectReference>("import", Arg.Any<CancellationToken>(), Arg.Any<object?[]?>())
            .Returns(Substitute.For<IJSObjectReference>());

        await RunAsync();
    }

    [Fact(DisplayName = "Fails when the editor's module does not import")]
    public async Task ModuleMissing_Fails()
    {
        _js.InvokeAsync<IJSObjectReference>("import", Arg.Any<CancellationToken>(), Arg.Any<object?[]?>())
            .ThrowsAsync(new JSException("Importing a module script failed."));

        (await Should.ThrowAsync<InvalidOperationException>(RunAsync)).Message.ShouldContain("editor");
    }
}
