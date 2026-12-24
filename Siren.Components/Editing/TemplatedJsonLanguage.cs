using Mythetech.Editor.Core;

namespace Siren.Components.Editing;

/// <summary>
/// Checks, formats and outlines JSON that may have <c>{{variables}}</c> where its values go.
/// </summary>
public sealed class TemplatedJsonLanguage : IFormattingProvider, IDiagnosticsProvider, IDocumentSymbolProvider
{
    /// <summary>
    /// How many spaces a level is indented.
    /// </summary>
    public const int IndentSize = 2;

    // Quick enough up to about this length to run where it is called; anything longer goes to another thread
    private const int QuickLength = 200_000;

    private static readonly JsonLanguageService Json = new(IndentSize, insertSpaces: true);

    public static TemplatedJsonLanguage Instance { get; } = new();

    public ValueTask<IReadOnlyList<TextEdit>> FormatAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => RunAsync<IReadOnlyList<TextEdit>>(snapshot, async (json, covered) =>
        {
            var edits = await Json.FormatAsync(covered, cancellationToken);
            return [.. edits.Select(edit => edit with { Insert = json.Uncover(edit.Insert) })];
        }, cancellationToken);

    /// <summary>
    /// The first syntax error. A text with nothing in it has none, since a body can be left out.
    /// </summary>
    public ValueTask<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => string.IsNullOrWhiteSpace(snapshot.Text)
            ? ValueTask.FromResult<IReadOnlyList<Diagnostic>>([])
            : RunAsync(snapshot, async (_, covered) => await Json.GetDiagnosticsAsync(covered, cancellationToken), cancellationToken);

    public ValueTask<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => RunAsync<IReadOnlyList<DocumentSymbol>>(snapshot, async (_, covered) =>
        {
            var symbols = await Json.GetDocumentSymbolsAsync(covered, cancellationToken);
            return [.. symbols.Select(symbol => Uncover(symbol, snapshot.Text))];
        }, cancellationToken);

    private static DocumentSymbol Uncover(DocumentSymbol symbol, string text) => symbol with
    {
        Name = symbol.Name.Contains(TemplatedJson.Filler) ? text[(symbol.NameStart - 1)..(symbol.NameEnd + 1)] : symbol.Name,
        Detail = symbol.Detail?.Contains(TemplatedJson.Filler) == true ? null : symbol.Detail,
        Children = [.. symbol.Children.Select(child => Uncover(child, text))]
    };

    internal static async ValueTask<T> RunAsync<T>(
        DocumentSnapshot snapshot, Func<TemplatedJson, DocumentSnapshot, Task<T>> work, CancellationToken cancellationToken)
    {
        return snapshot.Text.Length <= QuickLength
            ? await CoverAndRunAsync()
            : await Task.Run(CoverAndRunAsync, cancellationToken);

        Task<T> CoverAndRunAsync()
        {
            var json = new TemplatedJson(snapshot.Text);
            return work(json, snapshot with { Text = json.Covered });
        }
    }
}
