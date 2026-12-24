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
