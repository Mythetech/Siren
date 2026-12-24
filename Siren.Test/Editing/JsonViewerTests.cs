using Bunit;
using Mythetech.Editor;
using Shouldly;
using Siren.Components.Editing;
using Siren.Test.Infrastructure;

namespace Siren.Test.Editing;

public class JsonViewerTests : TestContext
{
    public JsonViewerTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddEditors();
    }

    private IRenderedComponent<JsonViewer> Render(string text) => RenderComponent<JsonViewer>(p => p.Add(x => x.Text, text));

    [Fact(DisplayName = "New text replaces the document, and the same text keeps it as it was formatted")]
    public async Task Text_ReplacesTheDocumentOnlyWhenItChanges()
    {
        var cut = Render("""{"a":1}""");
        (await cut.InvokeAsync(cut.Instance.FormatAsync)).ShouldBe(FormatOutcome.Formatted);

        cut.SetParametersAndRender(p => p.Add(x => x.Text, """{"a":1}"""));
        cut.Instance.CurrentText.ShouldBe("{\n  \"a\": 1\n}");

        cut.SetParametersAndRender(p => p.Add(x => x.Text, """{"b":2}"""));
        cut.Instance.CurrentText.ShouldBe("""{"b":2}""");
        cut.FindComponent<MtCodeEditor>().Instance.Document.ShouldNotBeNull().IsClosed.ShouldBeFalse();
    }

    [Fact(DisplayName = "New text that arrives while the old is formatted is shown as it came")]
    public async Task Text_ReplacedWhileFormatting()
    {
        var cut = Render($"[{string.Join(',', Enumerable.Repeat("1", 1_000_000))}]");
        var old = cut.FindComponent<MtCodeEditor>().Instance.Document.ShouldNotBeNull();

        var formatting = cut.InvokeAsync(cut.Instance.FormatAsync);
        cut.SetParametersAndRender(p => p.Add(x => x.Text, "{}"));

        (await formatting).ShouldBe(FormatOutcome.Formatted);
        old.IsClosed.ShouldBeTrue();
        cut.Instance.CurrentText.ShouldBe("{}");
    }

    [Theory(DisplayName = "A document closes on the UI thread while it is followed, for new text and with the viewer")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UiThread_ClosesDocuments(bool replace)
    {
        var page = RenderComponent<Removable>(p => p.AddChildContent<JsonViewer>(viewer => viewer.Add(x => x.Text, "1")));
        Task followed;
        using (new UiThreadContext())
        {
            followed = page.FindComponent<MtCodeEditor>().Instance.Document.ShouldNotBeNull().FollowAsync();
            if (replace)
                page.FindComponent<JsonViewer>().SetParametersAndRender(p => p.Add(x => x.Text, "2"));
            else
                page.SetParametersAndRender(p => p.Add(x => x.IsRemoved, true));
        }

        await followed.WaitAsync(TimeSpan.FromSeconds(10));
        Renderer.UnhandledException.IsCompleted.ShouldBeFalse();
    }

    [Fact(DisplayName = "The text keeps the line endings it came with")]
    public void Text_KeepsItsLineEndings() => Render("{\r\n}").Instance.CurrentText.ShouldBe("{\r\n}");

    [Fact(DisplayName = "Text with an error in it is left alone")]
    public async Task BrokenText_IsLeftAlone()
    {
        var cut = Render("""{"a":}""");

        (await cut.InvokeAsync(cut.Instance.FormatAsync)).ShouldBe(FormatOutcome.HasErrors);

        cut.Instance.CurrentText.ShouldBe("""{"a":}""");
    }
}
