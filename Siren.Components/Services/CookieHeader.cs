namespace Siren.Components.Services;

/// <summary>
/// Takes the value of a Cookie header apart.
/// </summary>
public static class CookieHeader
{
    public const string Name = "Cookie";

    /// <summary>
    /// The <c>name=value</c> pairs in the header.
    /// </summary>
    public static IEnumerable<string> Pairs(string? value)
        => (value ?? "").Split(';').Select(Trim).Where(pair => pair != "");

    public static string NameOf(string pair) => Trim(pair.Split('=', 2)[0]);

    // Only these two: a byte of a letter outside ASCII can look like another kind of space
    public static string Trim(string text) => text.Trim(' ', '\t');
}
