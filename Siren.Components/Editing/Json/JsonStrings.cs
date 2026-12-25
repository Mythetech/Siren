using System.Text.Encodings.Web;
using System.Text.Json;

namespace Siren.Components.Editing.Json;

internal static class JsonStrings
{
    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The text between a string's quotes, with its escapes undone when they can be.
    /// </summary>
    public static string Decode(string raw, bool isClosed)
    {
        if (!raw.StartsWith('"'))
            return raw;

        var content = isClosed && raw.Length > 1 ? raw[1..^1] : raw[1..];
        if (!isClosed || !content.Contains('\\'))
            return content;

        try
        {
            return JsonSerializer.Deserialize<string>(raw) ?? content;
        }
        catch (JsonException)
        {
            return content;
        }
    }

    /// <summary>
    /// The text as it is written in JSON, with its quotes.
    /// </summary>
    public static string Quote(string text) => JsonSerializer.Serialize(text, Relaxed);

    /// <summary>
    /// The JSON value as it is written, keeping characters that need no escape.
    /// </summary>
    public static string Write(JsonElement value) => JsonSerializer.Serialize(value, Relaxed);
}
