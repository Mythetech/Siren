namespace Siren.Components.Services;

public static class CookieNames
{
    /// <summary>
    /// The names in the value of a Cookie header.
    /// </summary>
    public static IEnumerable<string> In(string? cookieHeader)
        => (cookieHeader ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(cookie => cookie.Split('=', 2)[0].TrimEnd());
}
