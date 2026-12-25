using Mythetech.Editor.Core;

namespace Siren.Components.Editing;

public static class DocumentText
{
    /// <summary>
    /// The snapshot's text with the line endings the document was opened with, as it is to be saved or sent.
    /// </summary>
    public static string WithLineEndings(this DocumentSnapshot snapshot, EditorDocument document) => document.LineEnding switch
    {
        LineEnding.CrLf => snapshot.Text.Replace("\n", "\r\n"),
        LineEnding.Cr => snapshot.Text.Replace('\n', '\r'),
        _ => snapshot.Text
    };
}
