using System.Net;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Interop;
using MudBlazor.Services;
using Mythetech.Editor;
using Mythetech.Framework.Components.Input;
using NSubstitute;
using Shouldly;
using Siren.Components.History;
using Siren.Components.Http;
using Siren.Components.Http.Comparison;
using Siren.Components.Http.Models;
using Siren.Components.Services;
using Siren.Components.Settings;
using Siren.Components.Shared;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class ResponseComparisonViewTests : TestContext
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private const string Uri = "https://api.example.com/users";

    private readonly SettingsState _settings = TestState.Settings();
    private readonly IHistoryService _history = Substitute.For<IHistoryService>();
    private readonly IResizeObserver _resize = Substitute.For<IResizeObserver>();
    private readonly RequestTabsState _tabs;
    private readonly ResponsePanelState _panel = new();
    private readonly List<HistoryRecord> _records = [];
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;

    public ResponseComparisonViewTests()
    {
        _history.GetHistory().Returns(_ => [.. _records]);
        _resize.Observe(Arg.Any<ElementReference>()).Returns(new BoundingClientRect { Width = 1200 });
        var observers = Substitute.For<IResizeObserverFactory>();
        observers.Create().Returns(_resize);

        _tabs = this.AddRequestTabs(_settings);
        Services.AddSingleton(_panel);
        Services.AddSingleton(Substitute.For<IJsApiService>());
        Services.AddSingleton(_history);
        Services.AddSingleton<IResponseComparer, ResponseComparer>();
        Services.AddSingleton<ISavedResponses, SavedResponses>();
        Services.AddMythetechEditor();
        Services.AddLogging();
        this.AddReadyJsGuards();
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(observers);
        _popovers = RenderComponent<MudPopoverProvider>();

        _panel.Show(ResponsePanelViewType.Compare);
    }

    private static RequestResult Response(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new() { ResponseText = body, HttpStatusCode = status, StatusCode = (int)status };

    private void Receive(string body, HttpStatusCode status = HttpStatusCode.OK, Guid? tabId = null, DateTimeOffset? at = null) =>
        _tabs.SetResponse(tabId ?? _tabs.Active.Id, Response(body, status), body, new ResponseOrigin("GET", Uri, at ?? DateTimeOffset.UtcNow));

    // Rendered through the panel, which is what follows the tabs
    private IRenderedComponent<ResponsePanel> Render() => RenderComponent<ResponsePanel>();

    private static MtDiffView Diff(IRenderedFragment cut) => cut.FindComponent<MtDiffView>().Instance;

    private static void ShouldShow(IRenderedFragment cut, string original, string modified) => cut.WaitForAssertion(() =>
    {
        Diff(cut).Original.ShouldBe(original);
        Diff(cut).Modified.ShouldBe(modified);
    }, Wait);

    private static void ShouldSay(IRenderedFragment cut, string text) => cut.WaitForAssertion(() =>
    {
        cut.Find(".response-comparison-notice").TextContent.ShouldContain(text);
        cut.FindComponents<MtDiffView>().ShouldBeEmpty();
    }, Wait);

    private static SirenIconButton Button(IRenderedFragment cut, string tooltip) =>
        cut.FindComponents<SirenIconButton>().Single(b => b.Instance.Tooltip.StartsWith(tooltip)).Instance;

    private static async Task ChooseAsync(IRenderedFragment cut, string toggle) =>
        await cut.FindAll(".mud-toggle-item").First(item => item.TextContent.Trim() == toggle).ClickAsync(new());

    internal static string[] Baselines(IRenderedFragment cut) =>
        [.. cut.FindComponent<MtSelect<ResponseComparisonView.BaselineOption>>()
            .FindComponents<MtSelectItem<ResponseComparisonView.BaselineOption>>()
            .Where(item => !item.Instance.Disabled).Select(item => item.Instance.Value!.Label)];

    private static Task ChooseBaselineAsync(IRenderedFragment cut, Func<ResponseComparisonView.BaselineOption, bool> choice)
    {
        var select = cut.FindComponent<MtSelect<ResponseComparisonView.BaselineOption>>();
        var option = select.FindComponents<MtSelectItem<ResponseComparisonView.BaselineOption>>()
            .Select(item => item.Instance.Value).OfType<ResponseComparisonView.BaselineOption>().First(choice);
        return select.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(option));
    }

    private HistoryRecord Save(string body, int minutesAgo, HttpStatusCode status = HttpStatusCode.OK, string uri = Uri)
    {
        var record = new HistoryRecord
        {
            RequestUri = uri, StatusCode = status, Response = Response(body, status), Timestamp = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo)
        };
        _records.Add(record);
        return record;
    }

    [Fact(DisplayName = "The response is compared with the one before it")]
    public void ComparesWithPrevious()
    {
        Receive("""{"id":1}""");
        Receive("""{"id":2}""");

        var cut = Render();

        ShouldShow(cut, "{\n  \"id\": 1\n}", "{\n  \"id\": 2\n}");
        Diff(cut).Language.ShouldBe(EditorLanguage.Json);
        Diff(cut).Name.ShouldBe($"{Uri} body");
        Diff(cut).Options.WordWrap.ShouldBeFalse();
    }

    [Fact(DisplayName = "Another response moves the comparison on, in the same diff view and under the same name")]
    public void NextResponse_MovesOn()
    {
        Receive("a");
        Receive("b");
        var cut = Render();
        ShouldShow(cut, "a", "b");
        var view = Diff(cut);
        var name = view.Name;

        Receive("c");

        ShouldShow(cut, "b", "c");
        Diff(cut).ShouldBeSameAs(view);
        Diff(cut).Name.ShouldBe(name);
        Diff(cut).Options.WordWrap.ShouldBeTrue();
    }

    [Fact(DisplayName = "Each step before there are two responses says what to do next")]
    public void BeforeTwoResponses_SaysWhatToDo()
    {
        var cut = Render();
        ShouldSay(cut, "then send it again");

        Receive("a");
        ShouldSay(cut, "Send the request again");
        Button(cut, "Next change").Disabled.ShouldBeTrue();

        Receive("b");
        ShouldShow(cut, "a", "b");
        Button(cut, "Next change").Disabled.ShouldBeFalse();
    }

    [Theory(DisplayName = "Responses with nothing to show say why")]
    [InlineData("a", "a", "The bodies are identical")]
    [InlineData("", "", "Both bodies are empty")]
    [InlineData("""{"a":1,"b":2}""", """{"b":2,"a":1}""", "The bodies hold the same JSON")]
    [InlineData("a\r\nb", "a\nb", "Only its line endings differ")]
    [InlineData("\0a", "\0b", "The two bodies differ")]
    [InlineData("\0a", "\0a", "No difference was found")]
    public void NothingToShow_SaysWhy(string previous, string current, string expected)
    {
        Receive(previous);
        Receive(current);

        var cut = Render();

        ShouldSay(cut, expected);
        cut.Markup.ShouldNotContain("status changed");
        Button(cut, "Previous change").Disabled.ShouldBeTrue();
    }

    [Fact(DisplayName = "Bodies past the limit say so")]
    public void TooLarge_SaysSo()
    {
        Receive(new string('a', ResponseComparer.MaxLength + 1));
        Receive("b");

        ShouldSay(Render(), "too large");
    }

    [Fact(DisplayName = "A notice about the bodies says when the status changed")]
    public void SameBodies_SayTheStatusChanged()
    {
        Receive("a");
        Receive("a", HttpStatusCode.InternalServerError);

        ShouldSay(Render(), "The status changed from 200 to 500.");
    }

    [Fact(DisplayName = "Headers and status are compared on their own")]
    public async Task Headers_AreComparedOnTheirOwn()
    {
        Receive("a");
        Receive("a", HttpStatusCode.NotFound);
        var cut = Render();
        ShouldSay(cut, "identical");

        await ChooseAsync(cut, "headers");

        ShouldShow(cut, "Status: 200", "Status: 404");
        Diff(cut).Name.ShouldBe($"{Uri} headers");
    }

    [Fact(DisplayName = "Another tab shows its own comparison")]
    public void AnotherTab_ShowsItsOwn()
    {
        var first = _tabs.Active.Id;
        Receive("a");
        Receive("b");
        var cut = Render();
        ShouldShow(cut, "a", "b");

        var second = _tabs.OpenNew().Id;
        ShouldSay(cut, "No response yet");
        Receive("ignored", tabId: first);

        _tabs.Activate(first);
        ShouldShow(cut, "b", "ignored");
        _tabs.Activate(second);
        ShouldSay(cut, "No response yet");
    }

    [Fact(DisplayName = "With one response and older ones saved, the notice points to them")]
    public void OneResponse_PointsToSavedOnes()
    {
        Save("saved", 10);
        Receive("a");

        ShouldSay(Render(), "choose an older response above");
    }

    [Fact(DisplayName = "A saved response can be chosen, and stays chosen through new responses")]
    public async Task SavedResponse_StaysChosen()
    {
        Save("saved", 10, HttpStatusCode.Created);
        Save("other request", 5, uri: "https://api.example.com/teams");
        Receive("a");
        Receive("b");
        var cut = Render();
        cut.WaitForAssertion(() => Baselines(cut).Length.ShouldBe(2), Wait);
        Baselines(cut)[0].ShouldStartWith("Previous response, ");
        Baselines(cut)[1].ShouldEndWith(", 201, GET /users");

        await ChooseBaselineAsync(cut, option => option.Response is not null);
        ShouldShow(cut, "saved", "b");

        Receive("c");
        ShouldShow(cut, "saved", "c");

        await ChooseBaselineAsync(cut, option => option.Response is null);
        ShouldShow(cut, "b", "c");
    }

    [Fact(DisplayName = "A response chosen elsewhere is listed and compared once there is one to compare with")]
    public void ResponseChosenElsewhere_IsListed()
    {
        var record = Save("saved", 5, uri: "https://api.example.com/teams?page=2");
        _tabs.CompareWith(_tabs.Active.Id, ReceivedResponse.From(record));

        var cut = Render();

        ShouldSay(cut, "Send the request to compare its response with this one");
        Baselines(cut)[1].ShouldEndWith("GET /teams?page=2");

        Receive("a");
        ShouldShow(cut, "saved", "a");
    }

    [Fact(DisplayName = "Deleting history takes its responses out of the list")]
    public void DeletedHistory_LeavesTheList()
    {
        Save("saved", 10);
        Receive("a");
        var cut = Render();
        cut.WaitForAssertion(() => Baselines(cut).Length.ShouldBe(2), Wait);

        _records.Clear();
        _history.HistoryRecordsChanged += Raise.Event<Action<List<HistoryRecord>>>(new List<HistoryRecord>());

        cut.WaitForAssertion(() => Baselines(cut).Length.ShouldBe(1), Wait);
    }

    [Theory(DisplayName = "The list says how to save responses only while they are not saved")]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void NotSaving_SaysHowTo(bool saving, bool expected)
    {
        _settings.SaveHttpContent = saving;

        Render().FindComponents<MtSelectItem<ResponseComparisonView.BaselineOption>>().Any(item => item.Instance.Disabled).ShouldBe(expected);
    }

    [Fact(DisplayName = "The previous response stays first in the open list after another response, and the hint last")]
    public async Task OpenList_KeepsItsOrder()
    {
        _settings.SaveHttpContent = false;
        var noon = DateTimeOffset.UtcNow.Date.AddHours(12);
        Receive("a", at: noon);
        Receive("b", at: noon.AddMinutes(1));
        var cut = Render();
        ShouldShow(cut, "a", "b");
        Receive("c", at: noon.AddMinutes(2));
        ShouldShow(cut, "b", "c");

        await cut.Find(".mt-select").ClickAsync(new());

        var items = _popovers.FindAll(".mt-sel-item").Select(item => item.TextContent.Trim()).ToList();
        items.Count.ShouldBe(2);
        items[0].ShouldStartWith("Previous response, ");
        items[1].ShouldStartWith("To compare with older responses");
    }

    [Fact(DisplayName = "The layout is chosen in the bar and remembered")]
    public async Task Layout_IsChosenAndRemembered()
    {
        Receive("a");
        Receive("b");
        var cut = Render();
        ShouldShow(cut, "a", "b");
        Diff(cut).Layout.ShouldBe(DiffLayout.Unified);

        await ChooseAsync(cut, "side by side");

        Diff(cut).Layout.ShouldBe(DiffLayout.SideBySide);
        _settings.ComparisonLayout.ShouldBe(DiffLayout.SideBySide);
    }

    [Fact(DisplayName = "A narrow panel is unified and does not offer the layouts")]
    public async Task NarrowPanel_IsUnified()
    {
        await _settings.SetComparisonLayoutAsync(DiffLayout.SideBySide);
        Receive("a");
        Receive("b");
        var cut = Render();
        ShouldShow(cut, "a", "b");
        Diff(cut).Layout.ShouldBe(DiffLayout.SideBySide);

        await cut.InvokeAsync(() => _resize.OnResized += Raise.Event<SizeChanged>(
            new Dictionary<ElementReference, BoundingClientRect> { [default] = new() { Width = 500 } }));

        cut.WaitForAssertion(() => Diff(cut).Layout.ShouldBe(DiffLayout.Unified), Wait);
        cut.Markup.ShouldNotContain("side by side");
        _settings.ComparisonLayout.ShouldBe(DiffLayout.SideBySide);
    }

    [Fact(DisplayName = "Leaving the view stops watching the width")]
    public async Task Leaving_StopsWatchingTheWidth()
    {
        var cut = Render();

        await cut.InvokeAsync(() => _panel.Show(ResponsePanelViewType.Body));

        cut.WaitForAssertion(() => cut.FindComponents<ResponseComparisonView>().ShouldBeEmpty(), Wait);
        await _resize.Received(1).DisposeAsync();
    }
}

public class ResponseComparisonViewTimingTests : TestContext
{
    private readonly List<TaskCompletionSource<ResponseComparison>> _comparisons = [];
    private readonly Dictionary<Guid, Func<Task<IReadOnlyList<ReceivedResponse>>>> _savedByTab = [];
    private readonly ISavedResponses _saved = Substitute.For<ISavedResponses>();
    private readonly IHistoryService _history = Substitute.For<IHistoryService>();
    private readonly RequestTabsState _tabs;

    public ResponseComparisonViewTimingTests()
    {
        var comparer = Substitute.For<IResponseComparer>();
        comparer.CompareAsync(default!, default!, default).ReturnsForAnyArgs(_ =>
        {
            _comparisons.Add(new TaskCompletionSource<ResponseComparison>());
            return _comparisons[^1].Task;
        });
        _saved.ForAsync(default!).ReturnsForAnyArgs(call => _savedByTab.TryGetValue(call.Arg<SirenNetworkRequest>().Id, out var load)
            ? load()
            : Task.FromResult<IReadOnlyList<ReceivedResponse>>([]));

        _tabs = this.AddRequestTabs();
        Services.AddSingleton(_history);
        Services.AddSingleton(_saved);
        Services.AddSingleton(comparer);
        Services.AddMythetechEditor();
        Services.AddLogging();
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
    }

    // A new list each time, as history gives
    private static Func<Task<IReadOnlyList<ReceivedResponse>>> Listing(params ReceivedResponse[] saved) =>
        () => Task.FromResult<IReadOnlyList<ReceivedResponse>>([.. saved]);

    private static ReceivedResponse SavedResponse(string uri) =>
        new(new RequestResult(), new ResponseOrigin("GET", uri, DateTimeOffset.UtcNow));

    private static ResponseComparison Changed(string text) =>
        new(new ComparedText(ComparedTextKind.Different, "", text), new ComparedText(ComparedTextKind.Identical));

    private void Receive(SirenNetworkRequest tab) => _tabs.SetResponse(tab.Id, new RequestResult(), "");

    private IRenderedComponent<ResponseComparisonView> Render(SirenNetworkRequest tab) =>
        RenderComponent<ResponseComparisonView>(p => p.Add(x => x.Tab, tab));

    private static void Show(IRenderedComponent<ResponseComparisonView> cut, SirenNetworkRequest tab) =>
        cut.SetParametersAndRender(p => p.Add(x => x.Tab, tab));

    [Fact(DisplayName = "A slower, older comparison never replaces a newer one, and a failed one is replaced by the next")]
    public async Task OnlyTheNewestComparisonShows()
    {
        var tab = _tabs.Active;
        Receive(tab);
        Receive(tab);
        var cut = Render(tab);
        cut.FindAll(".response-comparison-progress").Count.ShouldBe(1);
        Receive(tab);
        Show(cut, tab);

        await cut.InvokeAsync(() => _comparisons[1].SetResult(Changed("newer")));
        await cut.InvokeAsync(() => _comparisons[0].SetResult(Changed("older")));

        cut.WaitForAssertion(() => cut.FindComponent<MtDiffView>().Instance.Modified.ShouldBe("newer"));
        cut.FindAll(".response-comparison-progress").ShouldBeEmpty();

        Receive(tab);
        Show(cut, tab);
        cut.FindComponent<MtDiffView>().Instance.Modified.ShouldBe("newer");
        await cut.InvokeAsync(() => _comparisons[2].SetException(new InvalidOperationException("secret path")));

        cut.WaitForAssertion(() => cut.Find(".mud-alert").TextContent.ShouldContain("couldn't be compared"));
        cut.Markup.ShouldNotContain("secret path");
        cut.FindComponents<MtDiffView>().ShouldBeEmpty();

        Receive(tab);
        Show(cut, tab);
        await cut.InvokeAsync(() => _comparisons[3].SetResult(Changed("recovered")));

        cut.WaitForAssertion(() => cut.FindComponent<MtDiffView>().Instance.Modified.ShouldBe("recovered"));
        cut.FindAll(".mud-alert").ShouldBeEmpty();
    }

    [Fact(DisplayName = "Another tab's saved responses are never offered, and its own are listed while it is still comparing")]
    public async Task SavedResponses_FollowTheTabAtOnce()
    {
        var first = _tabs.Active;
        var second = _tabs.OpenNew();
        var loading = new TaskCompletionSource<IReadOnlyList<ReceivedResponse>>();
        _savedByTab[first.Id] = Listing(SavedResponse("https://api.example.com/first"));
        _savedByTab[second.Id] = () => loading.Task;
        foreach (var tab in new[] { first, first, second, second })
            Receive(tab);
        var cut = Render(first);
        ResponseComparisonViewTests.Baselines(cut).ShouldContain(label => label.EndsWith("GET /first"));

        Show(cut, second);
        ResponseComparisonViewTests.Baselines(cut).Length.ShouldBe(1);

        await cut.InvokeAsync(() => loading.SetResult([SavedResponse("https://api.example.com/second")]));
        cut.WaitForAssertion(() => ResponseComparisonViewTests.Baselines(cut).ShouldContain(label => label.EndsWith("GET /second")));
        cut.FindAll(".response-comparison-progress").Count.ShouldBe(1);
    }

    [Fact(DisplayName = "A comparison shows without waiting for the saved responses")]
    public async Task Comparison_DoesNotWaitForSavedResponses()
    {
        var tab = _tabs.Active;
        _savedByTab[tab.Id] = () => new TaskCompletionSource<IReadOnlyList<ReceivedResponse>>().Task;
        Receive(tab);
        Receive(tab);
        var cut = Render(tab);

        await cut.InvokeAsync(() => _comparisons[0].SetResult(Changed("shown")));

        cut.WaitForAssertion(() => cut.FindComponent<MtDiffView>().Instance.Modified.ShouldBe("shown"));
    }

    [Fact(DisplayName = "History that changes for another request leaves the picker alone")]
    public async Task UnrelatedHistory_KeepsThePicker()
    {
        var tab = _tabs.Active;
        _savedByTab[tab.Id] = Listing(SavedResponse("https://api.example.com/users"));
        var cut = Render(tab);
        var picker = cut.FindComponent<MtSelect<ResponseComparisonView.BaselineOption>>().Instance;

        await cut.InvokeAsync(() => _history.HistoryRecordsChanged += Raise.Event<Action<List<HistoryRecord>>>(new List<HistoryRecord>()));

        await _saved.Received(2).ForAsync(tab);
        cut.FindComponent<MtSelect<ResponseComparisonView.BaselineOption>>().Instance.ShouldBeSameAs(picker);
    }
}
