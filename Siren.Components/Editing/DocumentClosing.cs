using Mythetech.Editor.Core;

namespace Siren.Components.Editing;

public static class DocumentClosing
{
    /// <summary>
    /// Closes the document. Use it instead of Dispose while an editor may still be showing the document.
    /// </summary>
    // Dispose throws on the UI thread, where what follows the document runs at once and disconnects in the middle of it
    public static Task CloseAsync(this EditorDocument document) => Task.Run(document.Dispose);
}
