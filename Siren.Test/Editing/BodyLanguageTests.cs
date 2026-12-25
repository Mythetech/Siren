using Mythetech.Editor;
using Mythetech.Editor.Core;
using Shouldly;
using Siren.Components.Editing;
using Siren.Components.Variables;
using Siren.Test.Editing.Json;

namespace Siren.Test.Editing;

public class BodyLanguageTests
{
    private const string Schema = """{ "properties": { "status": { "type": "string", "enum": ["on", "off"], "description": "Whether it runs" } } }""";

    private readonly VariableFixture _variables = new();

    private BodyLanguage Language(string? contentType = "application/json", string? schema = Schema, string? fallback = null)
        => new(contentType, schema, new VariableLanguage(_variables.Lookup, fallback));

    private static DocumentSnapshot Snapshot(string text) => new(Guid.NewGuid(), text, 0);

    private async Task<IReadOnlyList<CompletionItem>> CompleteAsync(string marked, string? contentType = "application/json", char? typed = null)
    {
        var (text, position) = Caret.Parse(marked);
        var trigger = typed is { } character ? new CompletionTrigger(CompletionTriggerKind.Character, character) : new CompletionTrigger(CompletionTriggerKind.Invoked);
        return (await Language(contentType).GetCompletionsAsync(new CompletionRequest(Snapshot(text), position, trigger), default)).Items;
    }

    private async Task<string[]> LabelsWithoutSchemaAsync(string marked)
    {
        var (text, position) = Caret.Parse(marked);
        var request = new CompletionRequest(Snapshot(text), position, new CompletionTrigger(CompletionTriggerKind.Character, '"'));
        return [.. (await Language(schema: null).GetCompletionsAsync(request, default)).Items.Select(item => item.InsertText ?? item.Label)];
    }

    private async Task<string> AcceptAsync(string marked, string label)
    {
        var (text, _) = Caret.Parse(marked);
        var item = (await CompleteAsync(marked)).Single(item => item.Label == label);
        return text[..item.Range!.Value.From] + (item.InsertText ?? item.Label) + text[item.Range.Value.To..];
    }

    private async Task<IReadOnlyList<Diagnostic>> CheckAsync(string text, string? contentType = "application/json")
        => await Language(contentType).GetDiagnosticsAsync(Snapshot(text), default);

    [Theory(DisplayName = "The content type decides the language, and a body without one is JSON")]
    [InlineData(null, EditorLanguage.Json)]
    [InlineData("application/json; charset=utf-8", EditorLanguage.Json)]
    [InlineData("application/vnd.api+json", EditorLanguage.Json)]
    [InlineData("application/xml", EditorLanguage.Xml)]
    [InlineData("application/soap+xml", EditorLanguage.Xml)]
    [InlineData("text/html", EditorLanguage.Html)]
    [InlineData("application/xhtml+xml", EditorLanguage.Html)]
    [InlineData("text/plain", EditorLanguage.PlainText)]
    [InlineData("application/x-ndjson", EditorLanguage.PlainText)]
    public void Kind_FollowsTheContentType(string? contentType, EditorLanguage expected)
        => BodyLanguage.KindOf(contentType).ShouldBe(expected);

    [Theory(DisplayName = "Inside braces only variables are offered, and accepting one leaves a single closing pair")]
    [InlineData("""{ "a": "{{|" }""", """{ "a": "{{host}}" }""")]
    [InlineData("""{ "a": "{{|}}" }""", """{ "a": "{{host}}" }""")]
    [InlineData("""{ "a": "{{ho|}}" }""", """{ "a": "{{host}}" }""")]
    [InlineData("""{ "a": "{{re|gion}}" }""", """{ "a": "{{host}}" }""")]
    [InlineData("""{ "a": {{ho| }""", """{ "a": {{host}} }""")]
    public async Task InsideBraces_Variables(string marked, string expected)
    {
        (await CompleteAsync(marked)).ShouldAllBe(item => item.Kind == CompletionItemKind.Variable);
        (await AcceptAsync(marked, "host")).ShouldBe(expected);
    }

    [Fact(DisplayName = "Values made at send time complete after a dollar sign")]
    public async Task InsideBraces_Dynamic()
        => (await AcceptAsync("""{ "a": "{{$|" }""", "$uuid")).ShouldBe("""{ "a": "{{$uuid}}" }""");

    [Fact(DisplayName = "Asked for, variables come with their braces, after what the schema offers")]
    public async Task Invoked_OffersBoth()
    {
        var items = await CompleteAsync("""{ "status": "|" }""");

        items.Select(item => item.Label).ShouldContain("on");
        items.OrderBy(item => item.SortText, StringComparer.Ordinal).First().Label.ShouldBe("on");
        (await AcceptAsync("""{ "status": "|" }""", "{{host}}")).ShouldBe("""{ "status": "{{host}}" }""");
    }

    [Fact(DisplayName = "A single brace or a quote does not bring up variables")]
    public async Task Typed_OffersNoVariables()
    {
        (await CompleteAsync("{|", typed: '{')).ShouldBeEmpty();
        (await CompleteAsync("""{ "|" }""", typed: '"')).Select(item => item.Label).ShouldBe(["status"]);
    }

    [Theory(DisplayName = "Variables complete in a body of any language")]
    [InlineData("application/xml")]
    [InlineData("text/html")]
    [InlineData("text/plain")]
    public async Task Variables_InAnyLanguage(string contentType)
        => (await CompleteAsync("<a>{{|", contentType)).Select(item => item.Label).ShouldContain("host");

    [Theory(DisplayName = "A variable in place of a value is offered to the same property elsewhere, as it is written")]
    [InlineData("""[{ "id": {{host}} }, { "id": | }]""", "{{host}}")]
    [InlineData("""[{ "id": {{major}}.{{minor}} }, { "id": | }]""", "{{major}}.{{minor}}")]
    public async Task StandIn_IsOfferedAsWritten(string marked, string expected)
        => (await LabelsWithoutSchemaAsync(marked)).ShouldBe([expected]);

    [Theory(DisplayName = "A variable without quotes is offered neither inside quotes nor as a name")]
    [InlineData("""[{ "id": {{host}} }, { "id": "|" }]""")]
    [InlineData("""[{ {{host}}: 1 }, { "|" }]""")]
    public async Task StandIn_IsNotOffered(string marked) => (await LabelsWithoutSchemaAsync(marked)).ShouldBeEmpty();

    [Fact(DisplayName = "Nothing of the schema's is offered inside a variable")]
    public async Task InsideStandIn_OffersNoValues()
        => (await CompleteAsync("""{ "status": {{$secret:ke|y}} }""")).ShouldAllBe(item => item.Kind == CompletionItemKind.Variable);

    [Fact(DisplayName = "The value of a secret is never shown")]
    public async Task Secrets_AreMasked()
    {
        var items = await CompleteAsync("{{|");
        var hover = await Language().GetHoverAsync(new HoverRequest(Snapshot("{{token}}"), 3), default);

        items.ShouldAllBe(item => item.Detail == null || !item.Detail.Contains("hunter2"));
        items.Single(item => item.Label == "token").Detail!.ShouldContain("********");
        Text(hover!).ShouldContain("********");
        Text(hover!).ShouldNotContain("hunter2");
    }

    [Fact(DisplayName = "Pointing at a variable shows its value, and at a property what the schema says")]
    public async Task Hover_Explains()
    {
        const string text = """{ "status": "{{host}}" }""";
        var language = Language();

        var variable = await language.GetHoverAsync(new HoverRequest(Snapshot(text), text.IndexOf("host", StringComparison.Ordinal)), default);
        var property = await language.GetHoverAsync(new HoverRequest(Snapshot(text), text.IndexOf("status", StringComparison.Ordinal)), default);

        Text(variable!).ShouldContain("dev.example.com");
        Text(variable!).ShouldContain(VariableFixture.Environment);
        Text(property!).ShouldContain("Whether it runs");
        (await language.GetHoverAsync(new HoverRequest(Snapshot(text), 0), default)).ShouldBeNull();
    }

    [Fact(DisplayName = "A name the active environment lacks is a warning, in any language")]
    public async Task Undefined_Warns()
    {
        var found = (await CheckAsync("<a>{{nope}}{{host}}{{$uuid}}</a>", "application/xml")).ShouldHaveSingleItem();

        (found.From, found.To, found.Severity).ShouldBe((3, 11, DiagnosticSeverity.Warning));
        found.Message.ShouldContain(VariableFixture.Environment);
    }

    [Fact(DisplayName = "Without an active environment a variable is only pointed out")]
    public async Task NoEnvironment_Informs()
    {
        _variables.App.ActiveEnvironment = null;

        (await CheckAsync("""{ "a": "{{host}}" }""")).ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Information);
    }

    [Fact(DisplayName = "Without an active environment a fallback decides, when the text has one")]
    public async Task NoEnvironment_Fallback()
    {
        _variables.App.ActiveEnvironment = null;
        var language = Language(fallback: VariableGroups.SystemGroup);

        var found = (await language.GetDiagnosticsAsync(Snapshot("""{ "a": "{{region}}{{host}}" }"""), default)).ShouldHaveSingleItem();
        found.Severity.ShouldBe(DiagnosticSeverity.Warning);
        found.Message.ShouldBe("host isn't defined in Global");

        var request = new CompletionRequest(Snapshot("{{"), 2, new CompletionTrigger(CompletionTriggerKind.Invoked));
        var offered = (await language.GetCompletionsAsync(request, default)).Items.Select(item => item.Label).ToList();
        offered.ShouldContain("region");
        offered.ShouldNotContain("host");
    }

    [Fact(DisplayName = "An active environment wins over the fallback")]
    public async Task Environment_WinsOverTheFallback()
        => (await Language(fallback: VariableGroups.SystemGroup).GetDiagnosticsAsync(Snapshot("""{ "a": "{{host}}" }"""), default)).ShouldBeEmpty();

    [Fact(DisplayName = "A variable in place of a value is no error, and an error after it is found where it is")]
    public async Task Errors_KeepTheirPlace()
    {
        (await CheckAsync("""{ "id": {{host}}, "on": true }""")).ShouldBeEmpty();
        (await CheckAsync("")).ShouldBeEmpty();

        const string broken = """{ "id": {{host}}, "on": tru }""";
        var error = (await CheckAsync(broken)).ShouldHaveSingleItem();
        error.Severity.ShouldBe(DiagnosticSeverity.Error);
        error.From.ShouldBeInRange(broken.IndexOf("tru", StringComparison.Ordinal), broken.Length);
    }

    [Fact(DisplayName = "Formatting lays JSON out around its variables")]
    public async Task Format_KeepsVariables()
    {
        var snapshot = Snapshot("""{"id":{{host}},"at":"{{$isoDate}}"}""");

        var edit = (await Language().FormatAsync(snapshot, default)).ShouldHaveSingleItem();

        edit.Insert.ShouldBe("{\n  \"id\": {{host}},\n  \"at\": \"{{$isoDate}}\"\n}");
        (await Language("application/xml").FormatAsync(snapshot, default)).ShouldBeEmpty();
    }

    [Fact(DisplayName = "The outline names a key that is a variable as it is written")]
    public async Task Symbols_KeepVariables()
    {
        var symbols = await Language().GetDocumentSymbolsAsync(Snapshot("""{ {{host}}: { "id": {{region}} } }"""), default);

        var symbol = symbols.ShouldHaveSingleItem();
        symbol.Name.ShouldBe("{{host}}");
        symbol.Children.ShouldHaveSingleItem().Name.ShouldBe("id");
    }

    [Fact(DisplayName = "Variables are colored with their braces")]
    public async Task Tokens_CoverTheBraces()
        => (await Language().GetSemanticTokensAsync(Snapshot("a {{host}} b"), default))
            .ShouldHaveSingleItem().ShouldBe(new SemanticToken(2, 10, VariableLanguage.TokenKind));

    private static string Text(HoverContent content)
        => string.Join('\n', content.Blocks.SelectMany(block => block.Runs).Select(run => run.Text));
}
