using System.Text.Json;
using Shouldly;
using Siren.Components.Http.Models;

namespace Siren.Test.Integration.HttpSendPath;

public class CookieRoundTripTests : IClassFixture<EchoHostFixture>
{
    private readonly EchoHostFixture _host;
    private readonly SendServices _services = new();

    public CookieRoundTripTests(EchoHostFixture host)
    {
        _host = host;
    }

    private async Task<string> CookieHeaderSentAsync(params KeyValuePair<string, string>[] headers)
    {
        var result = await _services.SendAsync(new HttpRequest
        {
            BodyType = RequestBodyType.None,
            Method = HttpMethod.Get,
            RequestUri = $"{_host.BaseUrl}/echo",
            Headers = [.. headers],
        });

        using var echo = JsonDocument.Parse(result.ResponseText);
        return echo.RootElement.GetProperty("headers").TryGetProperty("Cookie", out var cookie) ? cookie.GetString()! : "";
    }

    [Fact(DisplayName = "Cookies a server sets come back on the next request to it")]
    public async Task Cookies_ComeBack()
    {
        await _services.SendAsync(new HttpRequest { Method = HttpMethod.Get, RequestUri = $"{_host.BaseUrl}/cookies" });

        (await CookieHeaderSentAsync()).ShouldBe("a=1; b=2");
    }

    [Fact(DisplayName = "Cookies of another server stay with it")]
    public async Task OtherServersCookies_AreNotSent()
    {
        var response = new HttpResponseMessage { RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://other.example/") };
        response.Headers.Add("Set-Cookie", $"other=1; Expires={DateTimeOffset.UtcNow.AddDays(1):R}");
        _services.Cookies.ParseCookies(response);

        (await CookieHeaderSentAsync()).ShouldBe("");
    }

    [Fact(DisplayName = "A typed cookie is used instead of a stored one with the same name")]
    public async Task TypedCookie_Wins()
    {
        await _services.SendAsync(new HttpRequest { Method = HttpMethod.Get, RequestUri = $"{_host.BaseUrl}/cookies" });

        (await CookieHeaderSentAsync(KeyValuePair.Create("Cookie", "a=typed; c=3"))).ShouldBe("a=typed; c=3; b=2");
    }

    [Theory(DisplayName = "A cookie with letters outside ASCII goes back as the server wrote it")]
    [InlineData("José")]
    [InlineData("voilà")]
    [InlineData("Å")]
    public async Task NonAsciiCookie_ComesBack(string value)
    {
        await _services.SendAsync(new HttpRequest { Method = HttpMethod.Get, RequestUri = $"{_host.BaseUrl}/latin-cookie?value={Uri.EscapeDataString(value)}" });

        (await CookieHeaderSentAsync()).ShouldBe($"name={value}");
    }
}
