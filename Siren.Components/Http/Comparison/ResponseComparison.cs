using Mythetech.Editor;

namespace Siren.Components.Http.Comparison;

public enum ComparedTextKind
{
    Different,
    Identical,

    /// <summary>The same text, with characters in it that stand for bytes that were not text.</summary>
    IdenticalAsRead,

    /// <summary>The same JSON, written with other spacing, escapes or key order.</summary>
    SameJson,

    /// <summary>The same text apart from its line endings.</summary>
    SameLines,

    /// <summary>Neither side has any text.</summary>
    Empty,

    Binary,
    IdenticalBinary,
    TooLarge,
}

/// <summary>
/// How two texts compare. They are given only when they are <see cref="ComparedTextKind.Different"/>.
/// </summary>
public sealed record ComparedText(
    ComparedTextKind Kind,
    string Original = "",
    string Modified = "",
    EditorLanguage Language = EditorLanguage.PlainText);

/// <summary>
/// What differs between an earlier response and a later one.
/// </summary>
/// <param name="Body">The two bodies</param>
/// <param name="Headers">The two statuses and lists of headers</param>
public sealed record ResponseComparison(ComparedText Body, ComparedText Headers);
