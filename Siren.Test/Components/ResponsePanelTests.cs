using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Mythetech.Editor;
using NSubstitute;
using Shouldly;
using Siren.Components.Http;
using Siren.Components.Http.Models;
using Siren.Components.Services;
using Siren.Components.Shared;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class ResponsePanelTests : TestContext
{
    private readonly RequestTabsState _tabs;
    private readonly IJsApiService _js = Substitute.For<IJsApiService>();

    public ResponsePanelTests()
    {
        _tabs = this.AddRequestTabs();
        Services.AddSingleton<ResponsePanelState>();
        Services.AddSingleton(_js);
        Services.AddLogging();
        this.AddEditors();
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
    }

    private SirenNetworkRequest OpenWithResponse(string displayText) => _tabs.Open(new SirenNetworkRequest
    {
        Request = new HttpRequest { RequestUri = "https://api.example.com/users", Method = HttpMethod.Get },
        Response = new RequestResult { StatusCode = 200, HttpStatusCode = System.Net.HttpStatusCode.OK },
        DisplayText = displayText,
    });

    private static MtCodeEditor Editor(IRenderedComponent<ResponsePanel> cut) => cut.FindComponent<MtCodeEditor>().Instance;

    private static string Text(IRenderedComponent<ResponsePanel> cut) => Editor(cut).Document.ShouldNotBeNull().Text;

    private static async Task ClickAsync(IRenderedComponent<ResponsePanel> cut, string tooltip)
    {
        var button = cut.FindComponents<SirenIconButton>().Single(b => b.Instance.Tooltip == tooltip);
        await cut.InvokeAsync(() => button.Instance.OnClick.InvokeAsync(new MouseEventArgs()));
    }

    [Fact(DisplayName = "The response editor shows the active tab's response")]
    public void Editor_ShowsActiveTabResponse()
    {
        OpenWithResponse("""{"id":1}""");

        var cut = RenderComponent<ResponsePanel>();

        Text(cut).ShouldBe("""{"id":1}""");
        Editor(cut).ReadOnly.ShouldBeTrue();
    }

    [Fact(DisplayName = "Switching tabs shows the other tab's response")]
    public void SwitchingTabs_ShowsOtherResponse()
    {
        var first = OpenWithResponse("""{"id":1}""");
        OpenWithResponse("""{"id":2}""");
        var cut = RenderComponent<ResponsePanel>();

        _tabs.Activate(first.Id);

        cut.WaitForAssertion(() => Text(cut).ShouldBe("""{"id":1}"""));
    }

    [Fact(DisplayName = "A new response for the active tab is shown")]
    public void NewResponse_IsShown()
    {
        var cut = RenderComponent<ResponsePanel>();

        _tabs.SetResponse(_tabs.Active.Id, new RequestResult { StatusCode = 200 }, """{"id":3}""");

        cut.WaitForAssertion(() => Text(cut).ShouldBe("""{"id":3}"""));
    }

    [Fact(DisplayName = "Editing the request leaves the response editor's document alone")]
    public void EditingRequest_KeepsTheDocument()
    {
        var tab = OpenWithResponse("""{"id":1}""");
        var cut = RenderComponent<ResponsePanel>();
        var document = Editor(cut).Document;

        _tabs.SetUri(tab.Id, "https://api.example.com/changed");
        cut.Render();

        Editor(cut).Document.ShouldBeSameAs(document);
    }

    [Fact(DisplayName = "Formatting lays the response out, and Copy takes it as it is shown")]
    public async Task Format_LaysOutWhatIsCopied()
    {
        const string formatted = "{\n  \"id\": 1\n}";
        OpenWithResponse("""{"id":1}""");
        var cut = RenderComponent<ResponsePanel>();

        await ClickAsync(cut, "Format");
        await ClickAsync(cut, "Copy");

        Text(cut).ShouldBe(formatted);
        await _js.Received(1).CopyToClipboardAsync(formatted);
    }

    [Fact(DisplayName = "Formatting a response that isn't JSON leaves it and says so")]
    public async Task Format_NotJson_SaysSo()
    {
        OpenWithResponse("<html>");
        var cut = RenderComponent<ResponsePanel>();

        await ClickAsync(cut, "Format");

        Text(cut).ShouldBe("<html>");
        Services.GetRequiredService<ISnackbar>().ShownSnackbars.ShouldHaveSingleItem().Severity.ShouldBe(Severity.Warning);
    }

    [Fact(DisplayName = "A response for a tab that is not active does not change the panel")]
    public void ResponseForOtherTab_DoesNotChangePanel()
    {
        var other = OpenWithResponse("""{"id":1}""");
        OpenWithResponse("""{"id":2}""");
        var cut = RenderComponent<ResponsePanel>();
        var document = Editor(cut).Document;

        _tabs.SetResponse(other.Id, new RequestResult { StatusCode = 500 }, "other tab's new response");
        cut.Render();

        Editor(cut).Document.ShouldBeSameAs(document);
        Text(cut).ShouldBe("""{"id":2}""");
    }
}
