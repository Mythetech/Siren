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
        => (value ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public static string NameOf(string pair) => pair.Split('=', 2)[0].TrimEnd();
}
