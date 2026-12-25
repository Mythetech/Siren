using Bunit;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using Shouldly;
using Siren.Components.Shared;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class SirenErrorBoundaryTests : TestContext
{
    private readonly Fault _fault = new();

    public SirenErrorBoundaryTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
    }

    private IRenderedComponent<SirenErrorBoundary> Render() =>
        RenderComponent<SirenErrorBoundary>(p => p.Add(x => x.ChildContent, Fragile.With(_fault)));

    private static Task TryAgainAsync(IRenderedFragment cut) => cut.Find("button").ClickAsync(new MouseEventArgs());

    [Fact(DisplayName = "Content that renders is all that is shown")]
    public void WorkingContent_IsShownAlone()
    {
        _fault.On = false;

        var cut = Render();

        cut.Markup.Trim().ShouldBe(Fragile.Content);
    }

    [Fact(DisplayName = "Content that throws is replaced by a message that says nothing about the exception")]
    public void ThrowingContent_GivesAFixedMessage()
    {
        var cut = Render();

        cut.FindComponent<MudAlert>().Instance.Severity.ShouldBe(Severity.Error);
        cut.Markup.ShouldContain("Something went wrong");
        cut.Markup.ShouldNotContain(Fragile.ExceptionText);
        cut.Markup.ShouldNotContain(nameof(InvalidOperationException));
    }

    [Fact(DisplayName = "Trying again brings the content back once it can render")]
    public async Task TryAgain_BringsTheContentBack()
    {
        var cut = Render();
        _fault.On = false;

        await TryAgainAsync(cut);

        cut.Markup.Trim().ShouldBe(Fragile.Content);
    }

    [Fact(DisplayName = "Trying again while the content still throws gives the message again")]
    public async Task TryAgain_WhileStillBroken_GivesTheMessageAgain()
    {
        var cut = Render();

        await TryAgainAsync(cut);

        cut.FindComponents<MudAlert>().Count.ShouldBe(1);
    }
}
