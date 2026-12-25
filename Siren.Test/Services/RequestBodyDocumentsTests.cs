using Microsoft.Extensions.Logging;
using Mythetech.Editor.Core;
using NSubstitute;
using Shouldly;
using Siren.Components.Http;
using Siren.Components.Http.Models;
using Siren.Test.Infrastructure;

namespace Siren.Test.Services;

public class RequestBodyDocumentsTests : IAsyncLifetime
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly RequestTabsState _tabs = TestState.Tabs();
    private readonly ILogger<RequestBodyDocuments> _log = Substitute.For<ILogger<RequestBodyDocuments>>();
    private readonly RequestBodyDocuments _documents;

    public RequestBodyDocumentsTests() => _documents = new RequestBodyDocuments(_tabs, _log);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _documents.DisposeAsync();

    private EditorDocument Open(string body)
    {
        _tabs.ReplaceRequest(_tabs.Active.Id, new HttpRequest { RawBody = body });
        return _documents.For(_tabs.Active);
    }

    private static void Type(EditorDocument document, string text) => document.Edit("test", document.Text.Length, document.Text.Length, text);

    private async Task ShouldBecomeAsync(SirenNetworkRequest tab, string body)
    {
        using var timeout = new CancellationTokenSource(Wait);
        while (tab.Request!.RawBody != body && !timeout.IsCancellationRequested)
            await Task.Delay(10);

        tab.Request!.RawBody.ShouldBe(body);
    }

    private static async Task ShouldCloseAsync(EditorDocument document)
    {
        using var timeout = new CancellationTokenSource(Wait);
        while (!document.IsClosed && !timeout.IsCancellationRequested)
            await Task.Delay(10);

        document.IsClosed.ShouldBeTrue();
    }

    [Fact(DisplayName = "A tab keeps one document, which starts with its body")]
    public void For_KeepsTheDocument()
    {
        var document = Open("{}");

        document.Text.ShouldBe("{}");
        _documents.For(_tabs.Active).ShouldBeSameAs(document);
    }

    [Fact(DisplayName = "What is typed reaches the tab it was typed in, active or not")]
    public async Task Typing_ReachesItsTab()
    {
        var tab = _tabs.Active;
        var document = Open("{");
        _tabs.OpenNew();

        Type(document, "}");

        await ShouldBecomeAsync(tab, "{}");
        _tabs.Active.Request!.RawBody.ShouldBe("");
        _documents.For(tab).ShouldBeSameAs(document);
    }

    [Fact(DisplayName = "Committing stores what is typed at once")]
    public void Commit_StoresAtOnce()
    {
        var document = Open("{");
        Type(document, "}");

        _documents.Commit(_tabs.Active.Id);

        _tabs.Active.Request!.RawBody.ShouldBe("{}");
    }

    [Fact(DisplayName = "A tab whose request is replaced gets a new document, and the old one can't write to it")]
    public async Task Replaced_StartsAnew()
    {
        var old = Open("old");

        var document = Open("new");

        document.ShouldNotBeSameAs(old);
        document.Text.ShouldBe("new");
        _documents.Commit(_tabs.Active.Id);
        _tabs.Active.Request!.RawBody.ShouldBe("new");
        await ShouldCloseAsync(old);
    }

    [Fact(DisplayName = "A request can be replaced, and a tab closed, on the UI thread while an editor follows the body")]
    public async Task UiThread_ClosesDocuments()
    {
        Task replaced, closed;
        using (new UiThreadContext())
        {
            replaced = Open("old").FollowAsync();
            closed = Open("new").FollowAsync();
            _tabs.OpenNew();
            _tabs.Close(_tabs.Tabs[0].Id);
        }

        await Task.WhenAll(replaced, closed).WaitAsync(Wait);
    }

    [Fact(DisplayName = "A failure while storing is logged, and what is typed next is stored")]
    public async Task FailedStore_KeepsFollowing()
    {
        var tab = _tabs.Active;
        var document = Open("");
        _tabs.RequestChanged += Fail;
        Type(document, "a");
        await ShouldBecomeAsync(tab, "a");
        using (var timeout = new CancellationTokenSource(Wait))
            while (!_log.ReceivedCalls().Any())
                await Task.Delay(10, timeout.Token);
        _tabs.RequestChanged -= Fail;

        Type(document, "b");

        await ShouldBecomeAsync(tab, "ab");

        static void Fail(SirenNetworkRequest tab) => throw new InvalidOperationException();
    }

    [Fact(DisplayName = "Closing a tab closes its document and no other")]
    public async Task Close_ClosesTheDocument()
    {
        var closed = Open("a");
        var closedTab = _tabs.Active;
        _tabs.OpenNew();
        var kept = Open("b");

        _tabs.Close(closedTab.Id);

        await ShouldCloseAsync(closed);
        kept.IsClosed.ShouldBeFalse();
    }

    [Theory(DisplayName = "A body keeps its line endings, and is left alone until it is edited")]
    [InlineData("a\r\nb", "a\r\nb!")]
    [InlineData("a\nb", "a\nb!")]
    public void LineEndings_AreKept(string body, string edited)
    {
        var document = Open(body);

        _documents.Commit(_tabs.Active.Id);
        _tabs.Active.Request!.RawBody.ShouldBe(body);

        Type(document, "!");
        _documents.Commit(_tabs.Active.Id);
        _tabs.Active.Request!.RawBody.ShouldBe(edited);
    }

    [Fact(DisplayName = "Disposing closes every document")]
    public async Task Dispose_ClosesDocuments()
    {
        var document = Open("a");

        await _documents.DisposeAsync();

        document.IsClosed.ShouldBeTrue();
    }
}
