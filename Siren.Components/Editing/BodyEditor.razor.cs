using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Mythetech.Editor;
using Mythetech.Editor.Core;
using Siren.Components.Variables;

namespace Siren.Components.Editing;

/// <summary>
/// Edits a body in the language its content type calls for, with Siren's variables.
/// </summary>
public partial class BodyEditor : IAsyncDisposable
{
    private const string DiagnosticsSource = "body";

    private static readonly TimeSpan TokensDelay = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan DiagnosticsDelay = TimeSpan.FromMilliseconds(400);

    private MtCodeEditor? _editor;
    private EditorOptions _options = EditorOptions.Default;
    private BodyLanguage _language = default!;
    private EditorDocument? _watched;
    private string? _schema;
    private CancellationTokenSource _watching = new();
    private Task _watch = Task.CompletedTask;
    private bool _watchAgain;
    private bool _disposed;

    /// <summary>
    /// The document to edit. Its owner stores what is typed in it.
    /// </summary>
    [Parameter, EditorRequired] public EditorDocument Document { get; set; } = default!;

    /// <summary>
    /// The body's content type, which decides its language. Without one it is taken as JSON.
    /// </summary>
    [Parameter] public string? ContentType { get; set; }

    /// <summary>
    /// A JSON Schema for the body, as text, that completes and explains its properties.
    /// </summary>
    [Parameter] public string? Schema { get; set; }

    [Parameter] public bool WordWrap { get; set; }

    /// <summary>
    /// The environment that fills the body's variables while none is active. Without one they are sent as they are.
    /// </summary>
    [Parameter] public string? FallbackEnvironment { get; set; }

    [Inject] private VariableLookup Variables { get; set; } = default!;

    [Inject] private TimeProvider Time { get; set; } = default!;

    [Inject] private ILogger<BodyEditor> Logger { get; set; } = default!;

    protected override void OnInitialized() => Variables.Changed += HandleVariablesChanged;

    protected override void OnParametersSet()
    {
        _options = new EditorOptions(TabSize: TemplatedJsonLanguage.IndentSize, WordWrap: WordWrap);

        if (_language?.Kind != BodyLanguage.KindOf(ContentType) || _schema != Schema)
        {
            _schema = Schema;
            _language = new BodyLanguage(ContentType, Schema, new VariableLanguage(Variables, FallbackEnvironment));
            _watchAgain = true;
        }

        if (_watched != Document)
        {
            _watched = Document;
            _watchAgain = true;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_watchAgain || _disposed)
            return;

        _watchAgain = false;
        _watching.Cancel();
        _watching.Dispose();
        _watching = new CancellationTokenSource();
        _watch = WatchAsync(_watch, Document, _language, _watching.Token);
        await _watch;
    }

    /// <summary>
    /// Completes once everything typed so far is in the document.
    /// </summary>
    public async Task FlushAsync()
    {
        if (_editor is not null)
            await _editor.CheckSyncAsync();
    }

    public async Task<FormatOutcome> FormatAsync()
    {
        if (_editor is null || _language.Kind != EditorLanguage.Json)
            return FormatOutcome.NotSupported;

        var (document, language) = (Document, _language);
        await _editor.FormatAsync();
        var errors = await language.CheckSyntaxAsync(document.Snapshot(), CancellationToken.None);
        return errors.Count == 0 ? FormatOutcome.Formatted : FormatOutcome.HasErrors;
    }

    // Colors and checks the text after each pause in typing. The earlier watch ends first, so it can't publish over this one.
    private async Task WatchAsync(Task earlier, EditorDocument document, BodyLanguage language, CancellationToken cancellationToken)
    {
        await earlier;
        await Task.WhenAll(
            LogFailureAsync(SemanticTokensRunner.RunAsync(document, language, TokensDelay, Time, cancellationToken)),
            LogFailureAsync(DiagnosticsRunner.RunAsync(document, language, DiagnosticsSource, DiagnosticsDelay, Time, cancellationToken)));
    }

    // A failure ends with its document instead of keeping every later one from being watched
    private async Task LogFailureAsync(Task watching)
    {
        try
        {
            await watching;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to color or check a body");
        }
    }

    private void HandleVariablesChanged()
    {
        _watchAgain = true;
        InvokeAsync(StateHasChanged);
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        Variables.Changed -= HandleVariablesChanged;
        _watching.Cancel();
        await _watch;
        _watching.Dispose();
    }
}
