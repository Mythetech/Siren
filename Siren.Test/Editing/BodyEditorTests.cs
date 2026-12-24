using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Mythetech.Editor;
using Mythetech.Editor.Core;
using Shouldly;
using Siren.Components.Editing;
using Siren.Test.Infrastructure;

namespace Siren.Test.Editing;

public class BodyEditorTests : TestContext
{
    private readonly VariableFixture _variables = new();

    public BodyEditorTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddEditors();
        Services.AddSingleton(_variables.Lookup);
    }

    private IRenderedComponent<BodyEditor> Render(EditorDocument document, string? contentType = null) =>
        RenderComponent<BodyEditor>(p => p.Add(x => x.Document, document).Add(x => x.ContentType, contentType));

    private static IEnumerable<string> Problems(EditorDocument document) =>
        document.GetDiagnostics().Values.SelectMany(d => d.Items).Select(d => d.Message);

    [Theory(DisplayName = "The content type decides the language, and JSON is the default")]
    [InlineData(null, EditorLanguage.Json)]
    [InlineData("application/json; charset=utf-8", EditorLanguage.Json)]
    [InlineData("application/xml", EditorLanguage.Xml)]
    [InlineData("text/html", EditorLanguage.Html)]
    public void ContentType_DecidesTheLanguage(string? contentType, EditorLanguage language)
    {
        using var document = new EditorDocument("");

        Render(document, contentType).FindComponent<MtCodeEditor>().Instance.Language.ShouldBe(language);
    }

    [Fact(DisplayName = "An unknown variable is reported until it is defined")]
    public void UnknownVariable_IsReportedUntilDefined()
    {
        using var document = new EditorDocument("""{"a":"{{later}}"}""");
        var cut = Render(document);
        cut.WaitForAssertion(() => Problems(document).ShouldHaveSingleItem().ShouldContain("later"), TimeSpan.FromSeconds(5));

        _variables.Define("later", "1");

        cut.WaitForAssertion(() => Problems(document).ShouldBeEmpty(), TimeSpan.FromSeconds(5));
    }

    [Fact(DisplayName = "A document given to the editor later is checked too")]
    public void LaterDocument_IsChecked()
    {
        using var first = new EditorDocument("{}");
        using var second = new EditorDocument("""{"a":}""");
        var cut = Render(first);

        cut.SetParametersAndRender(p => p.Add(x => x.Document, second));

        cut.WaitForAssertion(() => Problems(second).ShouldNotBeEmpty(), TimeSpan.FromSeconds(5));
    }

    [Theory(DisplayName = "Formatting says what became of the text")]
    [InlineData("application/json", """{"a":}""", FormatOutcome.HasErrors)]
    [InlineData("application/xml", "<a/>", FormatOutcome.NotSupported)]
    [InlineData("application/json", """{"a":{{host}}}""", FormatOutcome.Formatted)]
    public async Task Format_SaysWhatHappened(string contentType, string text, FormatOutcome outcome)
    {
        using var document = new EditorDocument(text);
        var cut = Render(document, contentType);

        (await cut.InvokeAsync(cut.Instance.FormatAsync)).ShouldBe(outcome);
    }
}
