using System.Text.Json;
using Mythetech.Editor;
using Siren.Components.Http.Models;

namespace Siren.Components.Http.Comparison;

public interface IResponseComparer
{
    /// <summary>
    /// Compares two responses away from the calling thread, since a body can take a while to lay out.
    /// </summary>
    Task<ResponseComparison> CompareAsync(RequestResult original, RequestResult modified, CancellationToken cancellationToken = default);
}

public sealed class ResponseComparer : IResponseComparer
{
    /// <summary>
    /// The longest body, in characters, that is laid out and shown.
    /// </summary>
    public const int MaxLength = 5_000_000;

    // Deeply nested JSON can be many times longer indented than it was received
    private const int MaxIndentedLength = 4 * MaxLength;

    private const char Undecoded = '\uFFFD';

    private const int BinarySampleLength = 8_000;

    public Task<ResponseComparison> CompareAsync(RequestResult original, RequestResult modified, CancellationToken cancellationToken = default)
        => Task.Run(() => new ResponseComparison(
            CompareBodies(original.ResponseText ?? "", modified.ResponseText ?? "", cancellationToken),
            CompareHeaders(original, modified)), cancellationToken);

    private static ComparedText CompareBodies(string original, string modified, CancellationToken cancellationToken)
    {
        var same = original == modified;

        if (IsBinary(original) || IsBinary(modified))
            return new(same ? ComparedTextKind.IdenticalBinary : ComparedTextKind.Binary);

        if (same)
        {
            return new(original.Length == 0 ? ComparedTextKind.Empty
                : original.Contains(Undecoded) ? ComparedTextKind.IdenticalAsRead
                : ComparedTextKind.Identical);
        }

        if (original.Length > MaxLength || modified.Length > MaxLength)
            return new(ComparedTextKind.TooLarge);

        using var originalJson = JsonLayout.TryParse(original);
        using var modifiedJson = JsonLayout.TryParse(modified);
        cancellationToken.ThrowIfCancellationRequested();

        var language = CommonLanguage(LanguageOf(original, originalJson), LanguageOf(modified, modifiedJson));

        try
        {
            var originalText = originalJson is null ? original : JsonLayout.Indent(originalJson.RootElement, modifiedJson?.RootElement);
            cancellationToken.ThrowIfCancellationRequested();
            var modifiedText = modifiedJson is null ? modified : JsonLayout.Indent(modifiedJson.RootElement);

            if (originalJson is not null && modifiedJson is not null && originalText == modifiedText)
                return new(ComparedTextKind.SameJson);

            return originalText.Length > MaxIndentedLength || modifiedText.Length > MaxIndentedLength
                ? new(ComparedTextKind.TooLarge)
                : CompareTexts(originalText, modifiedText, language);
        }
        catch (InvalidOperationException)
        {
            // An escape for half a character is valid JSON but not valid text, so it cannot be written again
            return CompareTexts(original, modified, language);
        }
    }

    private static ComparedText CompareTexts(string original, string modified, EditorLanguage language = EditorLanguage.PlainText)
    {
        if (original == modified)
            return new(ComparedTextKind.Identical);

        return original.ReplaceLineEndings("\n") == modified.ReplaceLineEndings("\n")
            ? new(ComparedTextKind.SameLines)
            : new(ComparedTextKind.Different, original, modified, language);
    }

    private static ComparedText CompareHeaders(RequestResult original, RequestResult modified)
        => original.AllHeaders is { } originalHeaders && modified.AllHeaders is { } modifiedHeaders
            ? CompareTexts(
                HeaderLines(original, originalHeaders.SelectMany(header => header.Value, (header, value) => (header.Key, value))),
                HeaderLines(modified, modifiedHeaders.SelectMany(header => header.Value, (header, value) => (header.Key, value))))
            : CompareTexts(
                HeaderLines(original, original.Headers.Select(header => (header.Key, header.Value))),
                HeaderLines(modified, modified.Headers.Select(header => (header.Key, header.Value))));

    private static string HeaderLines(RequestResult response, IEnumerable<(string Name, string Value)> headers) => string.Join('\n', headers
        .OrderBy(header => header.Name, StringComparer.OrdinalIgnoreCase)
        .Select(header => $"{header.Name}: {header.Value}")
        .Prepend($"Status: {(int)response.HttpStatusCode}"));

    // Siren keeps a body as text, so bytes that were not text have become NULs and replacement characters
    private static bool IsBinary(string text)
    {
        if (text.Contains('\0'))
            return true;

        var sample = text.AsSpan(0, Math.Min(text.Length, BinarySampleLength));
        return sample.Count(Undecoded) > sample.Length / 10;
    }

    // Null when the body is empty and so goes with any language
    private static EditorLanguage? LanguageOf(string text, JsonDocument? json)
    {
        if (json is not null)
            return EditorLanguage.Json;

        var start = text.AsSpan().TrimStart();
        return start switch
        {
            [] => null,
            _ when start.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) => EditorLanguage.Xml,
            ['<', ..] => EditorLanguage.Html,
            _ => EditorLanguage.PlainText,
        };
    }

    private static EditorLanguage CommonLanguage(EditorLanguage? original, EditorLanguage? modified)
        => original is null || modified is null || original == modified
            ? original ?? modified ?? EditorLanguage.PlainText
            : EditorLanguage.PlainText;
}
