using Microsoft.AspNetCore.Components;
using Mythetech.Editor;
using Mythetech.Editor.Core;

namespace Siren.Components.Editing;

/// <summary>
/// Shows JSON to read, search and copy.
/// </summary>
public partial class JsonViewer : IAsyncDisposable
{
    private const string Author = "format";

    private readonly CancellationTokenSource _disposing = new();
    private readonly List<EditorDocument> _retired = [];

    private MtCodeEditor? _editor;
    private EditorOptions _options = EditorOptions.Default;
    private EditorDocument _document = default!;
    private string? _text;

    [Parameter, EditorRequired] public string Text { get; set; } = "";

    [Parameter] public bool Minimap { get; set; }

    protected override void OnParametersSet()
    {
        _options = new EditorOptions(TabSize: TemplatedJsonLanguage.IndentSize, Minimap: Minimap);

        if (_document is not null && _text == Text)
            return;

        if (_document is not null)
            _retired.Add(_document);

        _text = Text;
        _document = new EditorDocument(Text ?? "");
    }

    // Not before the render that gives the editor its new document, or it would show the old one closing
    protected override void OnAfterRender(bool firstRender)
    {
        foreach (var document in _retired)
            document.Dispose();

        _retired.Clear();
    }

    /// <summary>
    /// The text on screen, which differs from <see cref="Text"/> once it has been formatted.
    /// </summary>
    public string CurrentText => _document.Snapshot().WithLineEndings(_document);

    public Task OpenFindAsync() => _editor?.OpenFindAsync() ?? Task.CompletedTask;

    public async Task<FormatOutcome> FormatAsync()
    {
        var document = _document;
        var snapshot = document.Snapshot();

        try
        {
            var edits = await TemplatedJsonLanguage.Instance.FormatAsync(snapshot, _disposing.Token);
            if (edits is [var whole])
            {
                if (!document.IsClosed)
                    document.Edit(Author, whole.From, whole.To, whole.Insert);

                return FormatOutcome.Formatted;
            }

            var errors = await TemplatedJsonLanguage.Instance.GetDiagnosticsAsync(snapshot, _disposing.Token);
            return errors.Count == 0 ? FormatOutcome.Formatted : FormatOutcome.HasErrors;
        }
        catch (OperationCanceledException)
        {
            return FormatOutcome.Formatted;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _disposing.CancelAsync();
        _disposing.Dispose();
        _document?.Dispose();
    }
}
