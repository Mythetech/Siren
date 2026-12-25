using Mythetech.Editor;
using Mythetech.Editor.Core;
using Siren.Components.Editing.Json;

namespace Siren.Components.Editing;

/// <summary>
/// What a body editor knows about the text in it: the language its content type calls for, and Siren's variables.
/// </summary>
public sealed class BodyLanguage : ICompletionProvider, IHoverProvider, IFormattingProvider, IDiagnosticsProvider,
    ISemanticTokensProvider, IDocumentSymbolProvider
{
    private static readonly HtmlLanguageService HtmlService = new();

    private readonly VariableLanguage _variables;
    private readonly JsonSchema? _schema;

    public BodyLanguage(string? contentType, string? schema, VariableLanguage variables)
    {
        Kind = KindOf(contentType);
        _variables = variables;
        _schema = Kind == EditorLanguage.Json ? JsonSchema.TryParse(schema) : null;
        TriggerCharacters =
        [
            .. Kind switch
            {
                EditorLanguage.Json => ['"'],
                EditorLanguage.Html => HtmlService.TriggerCharacters,
                _ => Array.Empty<char>()
            },
            .. VariableLanguage.TriggerCharacters
        ];
    }

    public EditorLanguage Kind { get; }

    public IReadOnlyList<char> TriggerCharacters { get; }

    /// <summary>
    /// The language of a content type, taking a body without one as JSON, which is how it is sent.
    /// </summary>
    public static EditorLanguage KindOf(string? contentType)
    {
        var type = contentType?.Split(';')[0].Trim().ToLowerInvariant();

        return type switch
        {
            null or "" => EditorLanguage.Json,
            _ when type.EndsWith("json") && !type.EndsWith("ndjson") => EditorLanguage.Json,
            _ when type.Contains("html") => EditorLanguage.Html,
            _ when type.EndsWith("xml") => EditorLanguage.Xml,
            _ => EditorLanguage.PlainText
        };
    }

    public async ValueTask<CompletionList> GetCompletionsAsync(CompletionRequest request, CancellationToken cancellationToken)
    {
        var text = request.Snapshot.Text;

        if (VariableLanguage.IsInReference(text, request.Position))
            return new CompletionList(_variables.Complete(text, request.Position));

        var items = new List<CompletionItem>();
        if (request.Trigger.Character is not ('{' or '$'))
        {
            if (Kind == EditorLanguage.Json)
                items.AddRange(await TemplatedJsonLanguage.RunAsync(request.Snapshot,
                    (json, _) => Task.FromResult(JsonCompletion.Complete(json, request.Position, _schema)), cancellationToken));
            else if (Kind == EditorLanguage.Html)
                items.AddRange((await HtmlService.GetCompletionsAsync(request, cancellationToken)).Items);
        }

        if (request.Trigger.Kind == CompletionTriggerKind.Invoked)
            items.AddRange(_variables.Complete(text, request.Position));

        return new CompletionList(items);
    }

    public async ValueTask<HoverContent?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken)
    {
        if (await _variables.GetHoverAsync(request, cancellationToken) is { } variable)
            return variable;

        return Kind switch
        {
            EditorLanguage.Json when _schema is not null => await TemplatedJsonLanguage.RunAsync(request.Snapshot,
                (json, _) => Task.FromResult(JsonHover.Describe(json.Covered, request.Position, _schema)), cancellationToken),
            EditorLanguage.Html => await HtmlService.GetHoverAsync(request, cancellationToken),
            _ => null
        };
    }

    public ValueTask<IReadOnlyList<TextEdit>> FormatAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => Kind == EditorLanguage.Json
            ? TemplatedJsonLanguage.Instance.FormatAsync(snapshot, cancellationToken)
            : ValueTask.FromResult<IReadOnlyList<TextEdit>>([]);

    public async ValueTask<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        =>
        [
            .. await CheckSyntaxAsync(snapshot, cancellationToken),
            .. await _variables.GetDiagnosticsAsync(snapshot, cancellationToken)
        ];

    /// <summary>
    /// What is wrong with the text itself, whatever its variables stand for.
    /// </summary>
    public ValueTask<IReadOnlyList<Diagnostic>> CheckSyntaxAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => Kind == EditorLanguage.Json
            ? TemplatedJsonLanguage.Instance.GetDiagnosticsAsync(snapshot, cancellationToken)
            : ValueTask.FromResult<IReadOnlyList<Diagnostic>>([]);

    public ValueTask<IReadOnlyList<SemanticToken>> GetSemanticTokensAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => _variables.GetSemanticTokensAsync(snapshot, cancellationToken);

    public ValueTask<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => Kind switch
        {
            EditorLanguage.Json => TemplatedJsonLanguage.Instance.GetDocumentSymbolsAsync(snapshot, cancellationToken),
            EditorLanguage.Html => HtmlService.GetDocumentSymbolsAsync(snapshot, cancellationToken),
            _ => ValueTask.FromResult<IReadOnlyList<DocumentSymbol>>([])
        };
}
