using Mythetech.Editor.Core;

namespace Siren.Test.Infrastructure;

internal static class DocumentReading
{
    /// <summary>
    /// Reads what happens to the document until it closes, then disconnects, as an editor showing it does.
    /// </summary>
    public static async Task FollowAsync(this EditorDocument document)
    {
        using var connection = document.Connect("reader");
        while (await connection.Signals.WaitToReadAsync())
            connection.Signals.TryRead(out _);
    }
}
