using System.Text.RegularExpressions;

namespace Siren.Components.Variables;

/// <summary>
/// A <c>{{name}}</c> in a text.
/// </summary>
/// <param name="Start">Where the opening braces start.</param>
/// <param name="Length">The length with both pairs of braces.</param>
/// <param name="Name">What stands between the braces.</param>
public readonly record struct VariableReference(int Start, int Length, string Name)
{
    public int End => Start + Length;
}

/// <summary>
/// Finds the variables a text refers to. Everything that fills in, shows or completes them reads them here.
/// </summary>
public static partial class VariableReferences
{
    public static IEnumerable<VariableReference> Find(string? text)
        => string.IsNullOrEmpty(text) ? [] : Pattern().Matches(text).Select(ToReference);

    public static string Replace(string text, Func<VariableReference, string> replacement)
        => Pattern().Replace(text, match => replacement(ToReference(match)));

    /// <summary>
    /// Whether a variable with this name can be referred to at all.
    /// </summary>
    public static bool IsUsable(string name)
    {
        var match = Pattern().Match($"{{{{{name}}}}}");
        return match.Success && match.Groups[1].Value == name;
    }

    private static VariableReference ToReference(Match match) => new(match.Index, match.Length, match.Groups[1].Value);

    [GeneratedRegex(@"\{\{(\$?\w+(?::\S+?)?)\}\}")]
    private static partial Regex Pattern();
}
