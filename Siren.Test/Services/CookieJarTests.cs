using Shouldly;
using Siren.Components.Services;

namespace Siren.Test.Services;

public class CookieJarTests
{
    private readonly CookieService _cookies = new();

    private void Receive(string url, params string[] setCookie)
    {
        var response = new HttpResponseMessage { RequestMessage = new HttpRequestMessage(HttpMethod.Get, url) };
        response.Headers.TryAddWithoutValidation("Set-Cookie", setCookie);
        _cookies.ParseCookies(response);
    }

    private string SentTo(string url)
        => string.Join("; ", _cookies.GetCookies(new Uri(url)).Select(cookie => $"{cookie.Name}={cookie.Value}").Order());

    private static string In(TimeSpan time) => DateTimeOffset.UtcNow.Add(time).ToString("R");

    [Theory(DisplayName = "A cookie goes back only where the server that set it asked")]
    [InlineData("sid=1", "https://api.example.com/", "sid=1")]
    [InlineData("sid=1", "https://API.example.com:8443/deep/path", "sid=1")]
    [InlineData("sid=1", "https://other.example/", "")]
    [InlineData("sid=1", "https://sub.api.example.com/", "")]
    [InlineData("sid=1; Domain=example.com", "https://www.example.com/", "sid=1")]
    [InlineData("sid=1; Domain=.example.com", "https://example.com/", "sid=1")]
    [InlineData("sid=1; Domain=example.com", "https://notexample.com/", "")]
    [InlineData("sid=1; Domain=other.example", "https://other.example/", "")]
    [InlineData("sid=1; Secure", "http://api.example.com/", "")]
    [InlineData("sid=1; Secure", "https://api.example.com/", "sid=1")]
    [InlineData("sid=1; Path=/v1", "https://api.example.com/v1/items", "sid=1")]
    [InlineData("sid=1; Path=/v1", "https://api.example.com/v10", "")]
    public void Cookie_GoesWhereItBelongs(string setCookie, string url, string sent)
    {
        Receive("https://api.example.com/", setCookie);

        SentTo(url).ShouldBe(sent);
    }

    [Theory(DisplayName = "A cookie without a path belongs to the folder it was set in")]
    [InlineData("https://api.example.com/auth/other", "sid=1")]
    [InlineData("https://api.example.com/items", "")]
    public void DefaultPath_IsTheFolder(string url, string sent)
    {
        Receive("https://api.example.com/auth/login", "sid=1");

        SentTo(url).ShouldBe(sent);
    }

    [Theory(DisplayName = "A cookie on this machine works without a dot in the host name")]
    [InlineData("http://localhost:5000/")]
    [InlineData("http://127.0.0.1:5000/")]
    [InlineData("http://[::1]:5000/")]
    public void LocalCookie_IsSentBack(string url)
    {
        Receive(url, "sid=1; Path=/");

        SentTo(url).ShouldBe("sid=1");
    }

    [Fact(DisplayName = "A cookie lives until its end, and one without an end lives until the app closes")]
    public void Cookie_LivesUntilItsEnd()
    {
        Receive("https://api.example.com/",
            "session=1",
            $"future=1; Expires={In(TimeSpan.FromDays(1))}",
            $"past=1; Expires={In(TimeSpan.FromDays(-1))}",
            "epoch=1; Expires=Thu, 01-Jan-1970 00:00:00 GMT",
            "age=1; Max-Age=60",
            "over=1; Max-Age=0");

        SentTo("https://api.example.com/").ShouldBe("age=1; future=1; session=1");
        _cookies.GetCookies().Select(cookie => cookie.Name).Order().ShouldBe(["age", "future", "session"]);
    }

    [Fact(DisplayName = "A new value replaces the old one")]
    public void NewValue_ReplacesTheOld()
    {
        Receive("https://api.example.com/", "sid=1");
        Receive("https://api.example.com/", "sid=2");

        SentTo("https://api.example.com/").ShouldBe("sid=2");
    }

    [Theory(DisplayName = "A server removes a cookie by ending it")]
    [InlineData("sid=; Expires=Thu, 01 Jan 1970 00:00:00 GMT")]
    [InlineData("sid=; Max-Age=0")]
    [InlineData("sid=gone; Max-Age=-1")]
    public void EndedCookie_IsRemoved(string setCookie)
    {
        Receive("https://api.example.com/", "sid=1");
        Receive("https://api.example.com/", setCookie);

        SentTo("https://api.example.com/").ShouldBe("");
        _cookies.GetCookies().ShouldBeEmpty();
    }

    [Theory(DisplayName = "A value goes back exactly as the server wrote it")]
    [InlineData("x%3By%20z")]
    [InlineData("a,b=c,d")]
    [InlineData("\"quoted\"")]
    [InlineData("a=b==")]
    [InlineData("")]
    [InlineData("100%")]
    public void Value_IsKeptAsWritten(string value)
    {
        Receive("https://api.example.com/", $"v={value}; Path=/");

        SentTo("https://api.example.com/").ShouldBe($"v={value}");
        _cookies.GetCookies().ShouldHaveSingleItem().Value.ShouldBe(value);
    }

    [Theory(DisplayName = "An attribute that makes no sense is ignored, and the cookie is kept")]
    [InlineData("Expires=0")]
    [InlineData("Expires=Session")]
    [InlineData("Expires=Thu, 31 Feb 1970 00:00:00 GMT")]
    [InlineData("Expires=Thu, 01 Jan 1970 25:00:00 GMT")]
    [InlineData("Expires=Fri, 01-Jan-60 00:00:00 GMT")]
    [InlineData("Expires=")]
    [InlineData("Max-Age=soon")]
    [InlineData("Domain=")]
    [InlineData("Path=")]
    [InlineData("Path=/,b=2")]
    [InlineData("Max-Age=31536000000")]
    [InlineData("Max-Age=99999999999999999999")]
    [InlineData("Expires=Wed, 01-Jan-2098 00:00:00 UTC")]
    [InlineData("Expires=Thu, 01 Jan 1970 00:00:00 GMT; Max-Age=60")]
    public void OddAttribute_KeepsTheCookie(string attribute)
    {
        Receive("https://api.example.com/", $"sid=1; {attribute}");

        _cookies.GetCookies().ShouldHaveSingleItem().Name.ShouldBe("sid");
    }

    [Theory(DisplayName = "Every common way to write a date ends a cookie")]
    [InlineData("Thu, 01 Jan 1970 00:00:00 GMT")]
    [InlineData("Thu, 01-Jan-1970 00:00:01 GMT")]
    [InlineData("Thu, 01-Jan-70 00:00:00 GMT")]
    [InlineData("Thu, 01 Jan 1970 00:00:00 UTC")]
    [InlineData("Mon, 01 Jan 1970 00:00:00 GMT")]
    [InlineData("Thu Jan  1 00:00:00 1970")]
    [InlineData("Thu Jan 01 00:00:00 GMT 1970")]
    [InlineData("Thu Jan 01 1970 00:00:00 GMT+0000 (Coordinated Universal Time)")]
    public void PastDate_EndsTheCookie(string date)
    {
        Receive("https://api.example.com/", $"sid=1; Expires={date}");

        _cookies.GetCookies().ShouldBeEmpty();
    }

    [Fact(DisplayName = "A long value is kept")]
    public void LongValue_IsKept()
    {
        var value = new string('/', 4000);
        Receive("https://api.example.com/", $"v={value}");

        SentTo("https://api.example.com/").ShouldBe($"v={value}");
    }
}
