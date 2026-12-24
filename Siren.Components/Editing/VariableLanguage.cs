using Mythetech.Editor.Core;
using Siren.Components.Variables;

namespace Siren.Components.Editing;

/// <summary>
/// Colors, completes, explains and checks the <c>{{variables}}</c> in a text of any language.
/// </summary>
public sealed class VariableLanguage(VariableLookup variables, string? fallbackEnvironment = null) : ISemanticTokensProvider, IDiagnosticsProvider, IHoverProvider
{
    /// <summary>
    /// The kind variables are colored as. The body editor's CSS gives it Siren's color for variables.
    /// </summary>
    public const SemanticTokenKind TokenKind = SemanticTokenKind.Parameter;

    private const int MaxValueLength = 60;

    public static IReadOnlyList<char> TriggerCharacters { get; } = ['{', '$'];

    public ValueTask<IReadOnlyList<SemanticToken>> GetSemanticTokensAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => ValueTask.FromResult<IReadOnlyList<SemanticToken>>(
            [.. VariableReferences.Find(snapshot.Text).Select(r => new SemanticToken(r.Start, r.End, TokenKind))]);

    public ValueTask<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => ValueTask.FromResult<IReadOnlyList<Diagnostic>>(
            [.. VariableReferences.Find(snapshot.Text).Select(Check).OfType<Diagnostic>()]);

    public ValueTask<HoverContent?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken)
    {
        foreach (var reference in VariableReferences.Find(request.Snapshot.Text))
        {
            if (request.Position >= reference.Start && request.Position < reference.End)
                return ValueTask.FromResult<HoverContent?>(Explain(variables.Find(reference.Name, fallbackEnvironment)));
        }

        return ValueTask.FromResult<HoverContent?>(null);
    }

    /// <summary>
    /// Whether the position is after the opening braces of a variable that is being typed.
    /// </summary>
    public static bool IsInReference(string text, int position) => OpenBraces(text, position) is not null;

    /// <summary>
    /// The variables that can go at the position, inside braces that are already there or with their own.
    /// </summary>
    public IReadOnlyList<CompletionItem> Complete(string text, int position)
    {
        if (OpenBraces(text, position) is not { } name)
        {
            return [.. variables.All(fallbackEnvironment).Select(v => new CompletionItem(Braced(v.Name), CompletionItemKind.Variable, Note(v),
                FilterText: v.Name, SortText: SortText(v), Range: new CompletionRange(WordStart(text, position), position)))];
        }

        var end = position;
        while (end < text.Length && IsName(text[end]))
            end++;

        for (var brace = 0; brace < 2 && end < text.Length && text[end] == '}'; brace++)
            end++;

        return [.. variables.All(fallbackEnvironment).Select(v => new CompletionItem(v.Name, CompletionItemKind.Variable, Note(v),
            InsertText: v.Name + "}}", SortText: SortText(v), Range: new CompletionRange(name, end)))];
    }

    private Diagnostic? Check(VariableReference reference) => variables.Find(reference.Name, fallbackEnvironment).Outcome switch
    {
        VariableOutcome.NotDefined when reference.Name.StartsWith('$') => new Diagnostic(reference.Start, reference.End,
            DiagnosticSeverity.Warning, $"{reference.Name} isn't one of the values Siren can make"),
        VariableOutcome.NotDefined => new Diagnostic(reference.Start, reference.End,
            DiagnosticSeverity.Warning, $"{reference.Name} isn't defined in {variables.EnvironmentOr(fallbackEnvironment)}"),
        VariableOutcome.NoEnvironment => new Diagnostic(reference.Start, reference.End,
            DiagnosticSeverity.Information, "No environment is active, so this is sent as it is written"),
        _ => null
    };

    private static HoverContent Explain(VariableMeaning variable)
    {
        var blocks = new List<HoverBlock> { HoverBlock.Code(new HoverRun(Braced(variable.Name), TokenColor.Parameter)) };

        if (variable.Outcome == VariableOutcome.Filled)
        {
            blocks.Add(HoverBlock.Code(new HoverRun(Shorten(variable.Value))));
            blocks.Add(HoverBlock.Text(Kind(variable) is { } kind ? $"{variable.Source} ({kind})" : variable.Source ?? ""));
        }

        return new HoverContent(blocks, CompletionItemKind.Variable);
    }

    private static string Note(VariableMeaning variable)
        => variable.IsDynamic && variable.Name.StartsWith('$') ? variable.Source ?? "" : $"{Shorten(variable.Value)}, {variable.Source}";

    private static string? Kind(VariableMeaning variable) => variable switch
    {
        { IsSecret: true } => "secret",
        { IsDynamic: true } => "made when sent",
        _ => null
    };

    private static string Shorten(string? value)
    {
        var line = (value ?? "").ReplaceLineEndings(" ");
        return line.Length <= MaxValueLength ? line : $"{line[..MaxValueLength]}…";
    }

    // After a language's own suggestions, with the ones the user defined ahead of the built-in ones
    private static string SortText(VariableMeaning variable) => $"~{(variable.Name.StartsWith('$') ? 1 : 0)}{variable.Name}";

    private static string Braced(string name) => $"{{{{{name}}}}}";

    // Where the name of the variable being typed starts, just after its braces
    private static int? OpenBraces(string text, int position)
    {
        var start = position;
        while (start > 0 && IsName(text[start - 1]))
            start--;

        return start >= 2 && text[start - 1] == '{' && text[start - 2] == '{' ? start : null;
    }

    private static int WordStart(string text, int position)
    {
        var start = position;
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] is '_'))
            start--;

        return start;
    }

    private static bool IsName(char character) => char.IsLetterOrDigit(character) || character is '_' or '$';
}
