using Microsoft.JSInterop;
using Mythetech.Framework.Infrastructure.Smoke;

namespace Siren.Smoke;

/// <summary>
/// Passes when the editor's script module imports in the WebView. A publish that drops a static asset still renders
/// the shell, so without this the smoke run would pass an app whose editors cannot open.
/// </summary>
public sealed class EditorScriptsSmokeCheck(IJSRuntime js) : ISmokeCheck
{
    private const string EditorModule = "./_content/Mythetech.Editor/js/mt-editor.js";

    public string Name => "siren/editor-scripts";

    public TimeSpan Timeout => TimeSpan.FromSeconds(20);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var module = await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, EditorModule);
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException("The editor's module did not load in the WebView", ex);
        }
    }
}
