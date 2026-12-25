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
    private static Cookie WithValue(Cookie cookie, string value) => new()
    {
        Name = cookie.Name,
        Value = value,
        Domain = cookie.Domain,
        Path = cookie.Path,
        Expires = cookie.Expires,
        Secure = cookie.Secure,
        HttpOnly = cookie.HttpOnly,
    };

    private void Store(Uri uri, string name, string value, string attributes)
    {
        try
        {
            _jar.SetCookies(uri, $"{name}={Uri.EscapeDataString(value)}{attributes}");
        }
        catch (CookieException)
        {
            // A cookie the server may not set, such as one for another site
        }
    }

    public List<Cookie> ParseCookies(HttpResponseMessage response)
    {
        var cookies = new List<Cookie>();

        if (response.Headers.TryGetValues("Set-Cookie", out var cookieHeaders))
        {
            foreach (string header in cookieHeaders)
            {
                try
                {
                    var cookie = new Cookie();
                    var parts = header.Split(';');

                    // Parse the name-value pair
                    var nameValue = parts[0].Split(new[] { '=' }, 2);
                    if (nameValue.Length != 2 || string.IsNullOrWhiteSpace(nameValue[0])) 
                        continue;

                    cookie.Name = nameValue[0].Trim();
                    cookie.Value = nameValue[1].Trim();

                    // Parse attributes
                    foreach (var part in parts.Skip(1))
                    {
                        var attrParts = part.Split(new[] { '=' }, 2);
                        var attrName = attrParts[0].Trim().ToLowerInvariant();
                        var attrValue = attrParts.Length > 1 ? attrParts[1].Trim() : string.Empty;

                        switch (attrName)
                        {
                            case "domain":
                                cookie.Domain = attrValue;
                                break;
                            case "path":
                                cookie.Path = attrValue;
                                break;
                            case "expires":
                                if (DateTimeOffset.TryParse(attrValue, out var expires))
                                {
                                    cookie.Expires = expires.LocalDateTime;
                                }
                                break;
                            case "secure":
                                cookie.Secure = true;
                                break;
                            case "httponly":
                                cookie.HttpOnly = true;
                                break;
                        }
                    }

                    cookies.Add(cookie);

                    if (response.RequestMessage?.RequestUri is { } uri)
                        Store(uri, cookie.Name, cookie.Value, header[parts[0].Length..]);
                }
                catch (CookieException)
                {
                    // Skip invalid cookies
                    continue;
                }
            }
        }

        return cookies;
    }
}