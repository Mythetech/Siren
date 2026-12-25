using Microsoft.Extensions.Logging;
using Mythetech.Editor.Core;

namespace Siren.Components.Editing;

/// <summary>
/// Colors and checks a body. A failure is logged and finds nothing, because one that reached the editor's runners would
/// end them for as long as the body is open.
/// </summary>
internal sealed class BodyChecks(BodyLanguage language, ILogger logger) : ISemanticTokensProvider, IDiagnosticsProvider
{
    public ValueTask<IReadOnlyList<SemanticToken>> GetSemanticTokensAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => RunAsync(language.GetSemanticTokensAsync, snapshot, cancellationToken);

    public ValueTask<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
        => RunAsync(language.GetDiagnosticsAsync, snapshot, cancellationToken);

    private async ValueTask<IReadOnlyList<T>> RunAsync<T>(
        Func<DocumentSnapshot, CancellationToken, ValueTask<IReadOnlyList<T>>> check, DocumentSnapshot snapshot, CancellationToken cancellationToken)
    {
        try
        {
            return await check(snapshot, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Failed to color or check a body");
            return [];
        }
    }
}
