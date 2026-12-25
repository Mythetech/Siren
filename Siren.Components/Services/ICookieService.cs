using System.Globalization;
using System.Net;

namespace Siren.Components.Services;

/// <summary>
/// The cookies servers have set since the app started. All tabs share them, as tabs in a browser do.
/// </summary>
public interface ICookieService
{
    public List<Cookie> GetCookies();

    /// <summary>
    /// The cookies that belong on a request to this address.
    /// </summary>
    public List<Cookie> GetCookies(Uri uri);
    
    public void SaveCookie(Cookie cookie);
    
    public void DeleteCookie(string cookieName);
    
    public void DeleteAllCookies();
    
    /// <summary>
    /// Stores the cookies a response sets, and returns them as the server wrote them.
    /// </summary>
    public List<Cookie> ParseCookies(HttpResponseMessage response);
}

public class CookieService : ICookieService
{
    // What browsers keep, and three times their size for one cookie because values are escaped
    private const int Capacity = 3000;
    private const int CapacityPerDomain = 180;
    private const int LongestCookie = 3 * 4096;

    // A hundred years, in seconds
    private const long LongestAge = 100L * 365 * 24 * 60 * 60;

    private CookieContainer _jar = NewJar();

    private static CookieContainer NewJar() => new(Capacity, CapacityPerDomain, LongestCookie);

    public List<Cookie> GetCookies() => Read(_jar.GetAllCookies());

    public List<Cookie> GetCookies(Uri uri) => Read(_jar.GetCookies(uri));

    public void SaveCookie(Cookie cookie)
        => _jar.Add(WithValue(cookie, Uri.EscapeDataString(cookie.Value)));

    public void DeleteCookie(string cookieName)
    {
        foreach (var cookie in _jar.GetAllCookies().Where(x => x.Name == cookieName))
            cookie.Expired = true;
    }

    public void DeleteAllCookies() => _jar = NewJar();

    private static List<Cookie> Read(CookieCollection cookies)
        => cookies.Where(cookie => !cookie.Expired).Select(cookie => WithValue(cookie, Uri.UnescapeDataString(cookie.Value))).ToList();

    // The jar refuses some characters that servers do use in values, such as commas, so it holds them escaped
    private static Cookie WithValue(Cookie cookie, string value)
    {
        var copy = new Cookie
        {
            Name = cookie.Name,
            Value = value,
            Expires = cookie.Expires,
            Secure = cookie.Secure,
            HttpOnly = cookie.HttpOnly,
        };

        // Setting either, even to nothing, stops the jar from taking it from the address
        if (cookie.Domain != "")
            copy.Domain = cookie.Domain;
        if (cookie.Path != "")
            copy.Path = cookie.Path;

        return copy;
    }

    public List<Cookie> ParseCookies(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var headers))
            return [];

        var cookies = headers.Select(Parse).OfType<Cookie>().ToList();

        if (response.RequestMessage?.RequestUri is { } uri)
            cookies.ForEach(cookie => Store(uri, cookie));

        return cookies;
    }

    private void Store(Uri uri, Cookie cookie)
    {
        try
        {
            _jar.Add(uri, WithValue(cookie, Uri.EscapeDataString(cookie.Value)));
        }
        catch (CookieException)
        {
            // A cookie the server may not set, such as one for another site
        }
    }

    // Like browsers, it ignores an attribute it cannot read and keeps the cookie
    private static Cookie? Parse(string header)
    {
        var parts = header.Split(';');
        var nameValue = parts[0].Split('=', 2);
        if (nameValue.Length != 2 || string.IsNullOrWhiteSpace(nameValue[0]))
            return null;

        Cookie cookie;
        try
        {
            cookie = new Cookie(nameValue[0].Trim(), nameValue[1].Trim());
        }
        catch (CookieException)
        {
            return null;
        }

        DateTime? endOfMaxAge = null;

        foreach (var part in parts.Skip(1))
        {
            var attribute = part.Split('=', 2);
            var value = attribute.Length > 1 ? attribute[1].Trim() : "";

            switch (attribute[0].Trim().ToLowerInvariant())
            {
                case "domain" when value != "":
                    cookie.Domain = value;
                    break;
                case "path" when value.StartsWith('/') && !value.Contains(','):
                    cookie.Path = value;
                    break;
                case "expires" when ParseDate(value) is { } date:
                    cookie.Expires = date;
                    break;
                case "max-age" when long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var seconds):
                    endOfMaxAge = seconds <= 0 ? DateTime.UnixEpoch.ToLocalTime() : DateTime.Now.AddSeconds(Math.Min(seconds, LongestAge));
                    break;
                case "secure":
                    cookie.Secure = true;
                    break;
                case "httponly":
                    cookie.HttpOnly = true;
                    break;
            }
        }

        if (endOfMaxAge is { } end)
            cookie.Expires = end;

        return cookie;
    }

    private static DateTime? ParseDate(string text)
    {
        // Without the day of the week, which is often wrong and never needed
        var date = text[(text.IndexOf(',') + 1)..].Trim();
        if (date.EndsWith("UTC", StringComparison.OrdinalIgnoreCase))
            date = $"{date[..^3]}GMT";

        const DateTimeStyles styles = DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces;
        return DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, styles, out var parsed)
            || DateTimeOffset.TryParseExact(date, "ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture, styles, out parsed)
                ? parsed.LocalDateTime
                : null;
    }
}
