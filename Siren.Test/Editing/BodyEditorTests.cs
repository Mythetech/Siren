using System.Diagnostics;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mythetech.Editor;
using Mythetech.Editor.Core;
using NSubstitute;
using Shouldly;
using Siren.Components.Editing;
using Siren.Test.Infrastructure;

namespace Siren.Test.Editing;

public class BodyEditorTests : TestContext
{
    private readonly VariableFixture _variables = new();
    private readonly ILogger<BodyEditor> _log = Substitute.For<ILogger<BodyEditor>>();

    public BodyEditorTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddEditors();
        Services.AddSingleton(_variables.Lookup);
        Services.AddSingleton(_log);
    }

    private IRenderedComponent<BodyEditor> Render(EditorDocument document, string? contentType = null) =>
        RenderComponent<BodyEditor>(p => p.Add(x => x.Document, document).Add(x => x.ContentType, contentType));

    private static IEnumerable<string> Problems(EditorDocument document) =>
        document.GetDiagnostics().Values.SelectMany(d => d.Items).Select(d => d.Message);

    // What a document holds changes without a render, which is all bUnit's own waiting goes by
    private static async Task EventuallyAsync(Action assertion)
    {
        for (var waited = Stopwatch.StartNew(); ; await Task.Delay(20))
        {
            try
            {
                assertion();
                return;
            }
            catch (ShouldAssertException) when (waited.Elapsed < TimeSpan.FromSeconds(15))
            {
            }
        }
    }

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
    public async Task UnknownVariable_IsReportedUntilDefined()
    {
        using var document = new EditorDocument("""{"a":"{{later}}"}""");
        var cut = Render(document);
        await EventuallyAsync(() => Problems(document).ShouldHaveSingleItem().ShouldContain("later"));

        _variables.Define("later", "1");

        await EventuallyAsync(() => Problems(document).ShouldBeEmpty());
    }

    [Fact(DisplayName = "A document given to the editor later is checked too")]
    public async Task LaterDocument_IsChecked()
    {
        using var first = new EditorDocument("{}");
        using var second = new EditorDocument("""{"a":}""");
        var cut = Render(first);

        cut.SetParametersAndRender(p => p.Add(x => x.Document, second));

        await EventuallyAsync(() => Problems(second).ShouldNotBeEmpty());
    }

    [Fact(DisplayName = "A body that could not be checked does not keep the next one from being checked")]
    public async Task FailedCheck_LeavesTheNextOneAlone()
    {
        _variables.Define("broken", null!);
        using var first = new EditorDocument("""{"a":"{{broken}}"}""");
        using var second = new EditorDocument("""{"a":}""");
        var cut = Render(first);
        await EventuallyAsync(() => _log.ReceivedCalls().ShouldNotBeEmpty());

        cut.SetParametersAndRender(p => p.Add(x => x.Document, second));

        await EventuallyAsync(() => Problems(second).ShouldNotBeEmpty());
    }

    [Fact(DisplayName = "A check that fails doesn't keep what is typed next from being checked")]
    public async Task FailedCheck_ChecksTheNextEdit()
    {
        _variables.Define("broken", null!);
        using var document = new EditorDocument("""{"a":"{{broken}}"}""");
        Render(document);
        await EventuallyAsync(() => _log.ReceivedCalls().ShouldNotBeEmpty());

        document.ReplaceAll("test", """{"a":}""");

        await EventuallyAsync(() => Problems(document).ShouldNotBeEmpty());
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
