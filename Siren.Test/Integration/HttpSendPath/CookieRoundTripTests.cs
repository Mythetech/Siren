using System.Text.Json;
using Shouldly;
using Siren.Components.Http.Models;
using Siren.Components.Services;

namespace Siren.Test.Integration.HttpSendPath;

public class CookieRoundTripTests : IClassFixture<EchoHostFixture>
{
    private readonly EchoHostFixture _host;
    private readonly CookieService _cookies = new();
    private readonly HttpRequestClient _client;

    public CookieRoundTripTests(EchoHostFixture host)
    {
        _host = host;
        _client = TestHttpRequestClient.Create(cookies: _cookies);
    }

    private async Task<string> CookieHeaderSentAsync(params KeyValuePair<string, string>[] headers)
    {
        var result = await _client.SendHttpRequestAsync(new HttpRequest
        {
            Method = HttpMethod.Get,
            RequestUri = $"{_host.BaseUrl}/echo",
            Headers = [.. headers],
        }, CancellationToken.None);

        using var echo = JsonDocument.Parse(result.ResponseText);
        return echo.RootElement.GetProperty("headers").TryGetProperty("Cookie", out var cookie) ? cookie.GetString()! : "";
    }

    [Fact(DisplayName = "Cookies a server sets come back on the next request to it")]
    public async Task Cookies_ComeBack()
    {
        await _client.SendHttpRequestAsync(
            new HttpRequest { Method = HttpMethod.Get, RequestUri = $"{_host.BaseUrl}/cookies" }, CancellationToken.None);

        (await CookieHeaderSentAsync()).ShouldBe("a=1; b=2");
    }

    [Fact(DisplayName = "Cookies of another server stay with it")]
    public async Task OtherServersCookies_AreNotSent()
    {
        var response = new HttpResponseMessage { RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://other.example/") };
        response.Headers.Add("Set-Cookie", $"other=1; Expires={DateTimeOffset.UtcNow.AddDays(1):R}");
        _cookies.ParseCookies(response);

        (await CookieHeaderSentAsync()).ShouldBe("");
    }

    [Fact(DisplayName = "A typed cookie is used instead of a stored one with the same name")]
    public async Task TypedCookie_Wins()
    {
        await _client.SendHttpRequestAsync(
            new HttpRequest { Method = HttpMethod.Get, RequestUri = $"{_host.BaseUrl}/cookies" }, CancellationToken.None);

        (await CookieHeaderSentAsync(KeyValuePair.Create("Cookie", "a=typed; c=3"))).ShouldBe("a=typed; c=3; b=2");
    }
}
