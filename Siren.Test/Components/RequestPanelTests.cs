using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Mythetech.Editor;
using Mythetech.Framework.Infrastructure.Files;
using Mythetech.Framework.Infrastructure.MessageBus;
using NSubstitute;
using Shouldly;
using Siren.Components.Editing;
using Siren.Components.Http;
using Siren.Components.Http.Commands;
using Siren.Components.Http.Headers;
using Siren.Components.Http.Models;
using Siren.Components.RequestContextPanel;
using Siren.Components.RequestContextPanel.Authentication;
using Siren.Components.Services;
using Siren.Components.Shared;
using Siren.Components.Variables;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class RequestPanelTests : TestContext
{
    private readonly RequestTabsState _tabs;
    private readonly IMessageBus _bus = Substitute.For<IMessageBus>();
    private IConsumer<CommitRequestEdits>? _commitConsumer;

    public RequestPanelTests()
    {
        var variables = Substitute.For<IVariableService>();
        variables.GetVariables().Returns([]);
        variables.GetEnvironments().Returns([]);
        _bus.When(bus => bus.Subscribe(Arg.Any<IConsumer<CommitRequestEdits>>()))
            .Do(call => _commitConsumer = call.Arg<IConsumer<CommitRequestEdits>>());

        _tabs = this.AddRequestTabs();
        Services.AddSingleton(_bus);
        Services.AddSingleton(variables);
        Services.AddSingleton<VariableState>();
        Services.AddSingleton(Substitute.For<IJsApiService>());
        Services.AddSingleton<RequestAuthenticationState>();
        Services.AddSingleton(Substitute.For<IFileOpenService>());
        Services.AddLogging();
        this.AddEditors();
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
    }

    private static MtCodeEditor Editor(IRenderedComponent<RequestPanel> cut) => cut.FindComponent<MtCodeEditor>().Instance;

    // What the editor does with typing, once it has crossed from the browser
    private static void Type(IRenderedComponent<RequestPanel> cut, string text)
    {
        var document = Editor(cut).Document.ShouldNotBeNull();
        document.Edit("test", document.Text.Length, document.Text.Length, text);
    }

    private static Task ShowHeadersViewAsync(IRenderedComponent<RequestPanel> cut)
    {
        var dropdown = cut.FindComponent<PanelViewDropdown<RequestPanelViewType>>();
        return cut.InvokeAsync(() => dropdown.Instance.ValueChanged.InvokeAsync(RequestPanelViewType.Headers));
    }

    private static IEnumerable<string?> HeaderRowKeys(IRenderedComponent<RequestPanel> cut)
        => cut.FindComponent<HeadersEditor>().Instance.Headers.Select(h => h.Key);

    private static IEnumerable<string?> HeaderRowValues(IRenderedComponent<RequestPanel> cut)
        => cut.FindComponent<HeadersEditor>().Instance.Headers.Select(h => h.Value);

    /// <summary>
    /// The text boxes of a grid's rows in reading order: each row's name, then its value.
    /// </summary>
    private static IReadOnlyList<IElement> CellInputs<TComponent>(IRenderedComponent<RequestPanel> cut)
        where TComponent : IComponent
        => cut.FindComponent<TComponent>().FindAll("input").Where(input => input.GetAttribute("type") == "text").ToList();

    private static IReadOnlyList<DictionaryViewModel> FormRows(IRenderedComponent<RequestPanel> cut)
        => (cut.FindComponent<MudDataGrid<DictionaryViewModel>>().Instance.Items ?? []).ToList();

    private void ArrangeForm(RequestBodyType bodyType, params (string Key, string Value)[] fields)
    {
        _tabs.SetBodyType(_tabs.Active.Id, bodyType);
        _tabs.SetFormData(_tabs.Active.Id, fields.ToDictionary(field => field.Key, field => field.Value));
    }

    private static string SendButtonText(IRenderedComponent<RequestPanel> cut)
        => cut.Find(".send-request-button").TextContent.Trim();

    [Fact(DisplayName = "Typing in the URL field leaves the body editor's document alone")]
    public async Task TypingUrl_KeepsTheBodyDocument()
    {
        _tabs.ReplaceRequest(_tabs.Active.Id, new HttpRequest { RawBody = """{"name":"Ada"}""" });
        var cut = RenderComponent<RequestPanel>();
        var document = Editor(cut).Document;

        await cut.Find("input.tokenized-input").InputAsync(new ChangeEventArgs { Value = "https://api.example.com/users" });
        // Lets anything the input queued on the renderer finish before the editor is checked
        await cut.InvokeAsync(() => { });

        var request = _tabs.Active.Request.ShouldNotBeNull();
        request.RequestUri.ShouldBe("https://api.example.com/users");
        request.RawBody.ShouldBe("""{"name":"Ada"}""");
        Editor(cut).Document.ShouldBeSameAs(document);
    }

    [Fact(DisplayName = "Typing in the body editor reaches the active tab")]
    public void TypingBody_ReachesActiveTab()
    {
        var cut = RenderComponent<RequestPanel>();

        Type(cut, """{"name":"Ada"}""");

        cut.WaitForAssertion(() => _tabs.Active.Request.ShouldNotBeNull().RawBody.ShouldBe("""{"name":"Ada"}"""));
    }

    [Fact(DisplayName = "Each tab's body is edited in its own document, which it gets back on return")]
    public void SwitchingTabs_SwitchesDocuments()
    {
        var first = _tabs.Active;
        var cut = RenderComponent<RequestPanel>();
        Type(cut, "first");
        var document = Editor(cut).Document;

        _tabs.OpenNew();
        cut.WaitForAssertion(() => Editor(cut).Document.ShouldNotBeSameAs(document));
        Type(cut, "second");
        _tabs.Activate(first.Id);

        cut.WaitForAssertion(() => Editor(cut).Document.ShouldBeSameAs(document));
        document.ShouldNotBeNull().Text.ShouldBe("first");
    }

    [Fact(DisplayName = "A request loaded into the tab replaces the body on screen")]
    public void ReplacedRequest_ShowsItsBody()
    {
        var cut = RenderComponent<RequestPanel>();
        Type(cut, "typed");

        _tabs.ReplaceRequest(_tabs.Active.Id, new HttpRequest { RawBody = "loaded" });

        cut.WaitForAssertion(() => Editor(cut).Document.ShouldNotBeNull().Text.ShouldBe("loaded"));
        _tabs.Active.Request.ShouldNotBeNull().RawBody.ShouldBe("loaded");
    }

    [Fact(DisplayName = "CommitRequestEdits has the body in the tab by the time it completes")]
    public async Task CommitRequestEdits_StoresTheBody()
    {
        var cut = RenderComponent<RequestPanel>();
        Type(cut, "typed");

        await _commitConsumer.ShouldNotBeNull().Consume(new CommitRequestEdits());

        _tabs.Active.Request.ShouldNotBeNull().RawBody.ShouldBe("typed");
    }

    [Fact(DisplayName = "Formatting does nothing while the body is not on screen")]
    public async Task Format_WithoutTheBodyOnScreen_DoesNothing()
    {
        var cut = RenderComponent<RequestPanel>();
        Type(cut, """{"a":}""");
        await ShowHeadersViewAsync(cut);

        await cut.InvokeAsync(cut.Instance.FormatDocumentAsync);

        Services.GetRequiredService<ISnackbar>().ShownSnackbars.ShouldBeEmpty();
    }

    [Fact(DisplayName = "The Content-Type header decides the body's language")]
    public void ContentType_DecidesTheLanguage()
    {
        var cut = RenderComponent<RequestPanel>();
        Editor(cut).Language.ShouldBe(EditorLanguage.Json);

        _tabs.SetHeaders(_tabs.Active.Id, [new("content-type", "application/xml")]);

        cut.WaitForAssertion(() => Editor(cut).Language.ShouldBe(EditorLanguage.Xml));
    }

    [Fact(DisplayName = "The body editor gets the schema the request came with")]
    public void Schema_ReachesTheEditor()
    {
        _tabs.ReplaceRequest(_tabs.Active.Id, new HttpRequest { BodySchema = """{"type":"object"}""" });

        var cut = RenderComponent<RequestPanel>();

        cut.FindComponent<BodyEditor>().Instance.Schema.ShouldBe("""{"type":"object"}""");
    }

    [Fact(DisplayName = "Header rows follow the active tab")]
    public async Task HeaderRows_FollowActiveTab()
    {
        var first = _tabs.Active;
        _tabs.SetHeaders(first.Id, [new("X-First", "1")]);
        var second = _tabs.OpenNew();
        _tabs.SetHeaders(second.Id, [new("X-Second", "2")]);
        _tabs.Activate(first.Id);
        var cut = RenderComponent<RequestPanel>();
        await ShowHeadersViewAsync(cut);
        HeaderRowKeys(cut).ShouldBe(["X-First"]);

        _tabs.Activate(second.Id);

        cut.WaitForAssertion(() => HeaderRowKeys(cut).ShouldBe(["X-Second"]));
    }

    [Fact(DisplayName = "The button shows Cancel only for a tab that is sending")]
    public void SendButton_ShowsCancelOnlyForSendingTab()
    {
        var sending = _tabs.Active;
        var cut = RenderComponent<RequestPanel>();
        SendButtonText(cut).ShouldBe("Send");

        _tabs.SetSending(sending.Id, true);
        cut.WaitForAssertion(() => SendButtonText(cut).ShouldBe("Cancel"));

        _tabs.OpenNew();
        cut.WaitForAssertion(() => SendButtonText(cut).ShouldBe("Send"));
    }

    [Fact(DisplayName = "The method dropdown follows the active tab")]
    public void MethodDropdown_FollowsActiveTab()
    {
        _tabs.SetMethod(_tabs.Active.Id, HttpMethod.Get);
        var cut = RenderComponent<RequestPanel>();
        cut.WaitForAssertion(() => cut.FindComponent<HttpRequestMethodDropdown>().Instance.SelectedMethod.ShouldBe("GET"));

        _tabs.Open(new SirenNetworkRequest { Request = new HttpRequest { Method = HttpMethod.Post } });

        cut.WaitForAssertion(() => cut.FindComponent<HttpRequestMethodDropdown>().Instance.SelectedMethod.ShouldBe("POST"));
    }

    [Fact(DisplayName = "A header edit reaches the tab when it is committed, before the field loses focus")]
    public async Task HeaderEdit_ReachesTabOnCommit()
    {
        _tabs.SetHeaders(_tabs.Active.Id, [new("X-A", "1")]);
        var cut = RenderComponent<RequestPanel>();
        await ShowHeadersViewAsync(cut);

        // Enter commits a text box without moving focus, so the browser sends a change and no blur
        await CellInputs<HeadersEditor>(cut)[1].ChangeAsync(new ChangeEventArgs { Value = "2" });

        _tabs.Active.Request.ShouldNotBeNull().Headers.ShouldBe([new KeyValuePair<string, string>("X-A", "2")]);
    }

    [Fact(DisplayName = "A committed header edit survives the next render of the panel")]
    public async Task CommittedHeaderEdit_SurvivesRender()
    {
        _tabs.SetHeaders(_tabs.Active.Id, [new("X-A", "1")]);
        var cut = RenderComponent<RequestPanel>();
        await ShowHeadersViewAsync(cut);
        await CellInputs<HeadersEditor>(cut)[1].ChangeAsync(new ChangeEventArgs { Value = "2" });

        // A send starting on the tab renders the panel again
        _tabs.SetSending(_tabs.Active.Id, true);
        cut.WaitForAssertion(() => SendButtonText(cut).ShouldBe("Cancel"));

        HeaderRowValues(cut).ShouldBe(["2"]);
    }

    [Theory(DisplayName = "Storing a form field edit leaves the form rows in place")]
    [InlineData(RequestBodyType.FormData)]
    [InlineData(RequestBodyType.MultipartFormData)]
    public async Task FormFieldEdit_LeavesRowsInPlace(RequestBodyType bodyType)
    {
        ArrangeForm(bodyType, ("name", "Ada"), ("role", "admin"));
        var cut = RenderComponent<RequestPanel>();
        var rows = FormRows(cut);

        // Tab commits the cell and moves on, which the browser reports as a change and then a blur
        await CellInputs<MudDataGrid<DictionaryViewModel>>(cut)[0].ChangeAsync(new ChangeEventArgs { Value = "fullName" });
        await CellInputs<MudDataGrid<DictionaryViewModel>>(cut)[0].BlurAsync(new FocusEventArgs());
        await cut.InvokeAsync(() => { });

        _tabs.Active.Request.ShouldNotBeNull().FormData
            .ShouldBe(new Dictionary<string, string> { ["fullName"] = "Ada", ["role"] = "admin" });
        // The grid keys a row by its object, so a new object would throw away the cell that has just taken focus
        FormRows(cut).ShouldBe(rows);
    }

    [Theory(DisplayName = "A form field edit reaches the tab when it is committed, before the field loses focus")]
    [InlineData(RequestBodyType.FormData)]
    [InlineData(RequestBodyType.MultipartFormData)]
    public async Task FormFieldEdit_ReachesTabOnCommit(RequestBodyType bodyType)
    {
        ArrangeForm(bodyType, ("name", "Ada"));
        var cut = RenderComponent<RequestPanel>();

        await CellInputs<MudDataGrid<DictionaryViewModel>>(cut)[1].ChangeAsync(new ChangeEventArgs { Value = "Grace" });

        _tabs.Active.Request.ShouldNotBeNull().FormData.ShouldBe(new Dictionary<string, string> { ["name"] = "Grace" });
    }

    [Theory(DisplayName = "A form row whose name was cleared stays in the panel")]
    [InlineData(RequestBodyType.FormData)]
    [InlineData(RequestBodyType.MultipartFormData)]
    public async Task ClearedFormRow_Stays(RequestBodyType bodyType)
    {
        ArrangeForm(bodyType, ("name", "Ada"), ("role", "admin"));
        var cut = RenderComponent<RequestPanel>();

        await CellInputs<MudDataGrid<DictionaryViewModel>>(cut)[0].ChangeAsync(new ChangeEventArgs { Value = "" });
        await CellInputs<MudDataGrid<DictionaryViewModel>>(cut)[0].BlurAsync(new FocusEventArgs());
        await cut.InvokeAsync(() => { });

        _tabs.Active.Request.ShouldNotBeNull().FormData.ShouldBe(new Dictionary<string, string> { ["role"] = "admin" });
        FormRows(cut).Select(row => row.Key ?? "").ShouldBe(["", "role"]);
    }

    [Theory(DisplayName = "Form rows show form data that was changed elsewhere")]
    [InlineData(RequestBodyType.FormData)]
    [InlineData(RequestBodyType.MultipartFormData)]
    public void FormRows_ShowDataChangedElsewhere(RequestBodyType bodyType)
    {
        ArrangeForm(bodyType, ("name", "Ada"));
        var cut = RenderComponent<RequestPanel>();

        _tabs.SetFormData(_tabs.Active.Id, new Dictionary<string, string> { ["name"] = "Grace", ["role"] = "admin" });

        cut.WaitForAssertion(() => FormRows(cut).Select(row => $"{row.Key}={row.Value}").ShouldBe(["name=Grace", "role=admin"]));
    }

    [Theory(DisplayName = "Form rows follow the active tab")]
    [InlineData(RequestBodyType.FormData)]
    [InlineData(RequestBodyType.MultipartFormData)]
    public void FormRows_FollowActiveTab(RequestBodyType bodyType)
    {
        var first = _tabs.Active;
        ArrangeForm(bodyType, ("first", "1"));
        var second = _tabs.OpenNew();
        ArrangeForm(bodyType, ("second", "2"));
        _tabs.Activate(first.Id);
        var cut = RenderComponent<RequestPanel>();
        FormRows(cut).Select(row => row.Key).ShouldBe(["first"]);

        _tabs.Activate(second.Id);

        cut.WaitForAssertion(() => FormRows(cut).Select(row => row.Key).ShouldBe(["second"]));
    }
}
