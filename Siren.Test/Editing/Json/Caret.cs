namespace Siren.Test.Editing.Json;

/// <summary>
/// A text with a <c>|</c> where the cursor is.
/// </summary>
internal static class Caret
{
    public static (string Text, int Position) Parse(string marked)
    {
        var position = marked.IndexOf('|');
        return (marked.Remove(position, 1), position);
    }
}
