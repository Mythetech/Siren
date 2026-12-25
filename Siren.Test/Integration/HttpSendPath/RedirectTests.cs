using System.Text.Json;
using Shouldly;
using Siren.Components.Http;
using Siren.Components.Http.Models;
using Siren.Components.RequestContextPanel.Authentication;
using Siren.Components.Services;

namespace Siren.Test.Integration.HttpSendPath;

public class RedirectTests : IClassFixture<EchoHostFixture>
{
    private readonly EchoHostFixture _host;
    private readonly SendServices _services = new();

    public RedirectTests(EchoHostFixture host)
    {
        _host = host;
    }

    private string Redirect(int status, string to) => $"{_host.BaseUrl}/redirect?status={status}&to={Uri.EscapeDataString(to)}";

    private static HttpRequest Request(string method, string url, params (string Name, string Value)[] headers) => new()
    {
        Method = new HttpMethod(method),
        RequestUri = url,
        BodyType = method == "GET" ? RequestBodyType.None : RequestBodyType.Raw,
        RawBody = "the body",
        Headers = headers.Select(header => KeyValuePair.Create(header.Name, header.Value)).ToList(),
    };

    private async Task<JsonElement> EchoAsync(HttpRequest request)
    {
        var result = await _services.SendAsync(request);

        result.Error.ShouldBeNull();
        result.StatusCode.ShouldBe(200);
        return JsonDocument.Parse(result.ResponseText).RootElement.Clone();
    }

    private static string? Header(JsonElement echo, string name)
        => echo.GetProperty("headers").TryGetProperty(name, out var value) ? value.GetString() : null;

    [Theory(DisplayName = "A redirect keeps or changes the method and body as browsers do")]
    [InlineData(300, "POST", "GET", "")]
    [InlineData(301, "POST", "GET", "")]
    [InlineData(302, "POST", "GET", "")]
    [InlineData(303, "POST", "GET", "")]
    [InlineData(303, "PUT", "GET", "")]
    [InlineData(301, "PUT", "PUT", "the body")]
    [InlineData(302, "DELETE", "DELETE", "the body")]
    [InlineData(307, "POST", "POST", "the body")]
    [InlineData(308, "PATCH", "PATCH", "the body")]
    [InlineData(302, "GET", "GET", "")]
    public async Task Redirect_KeepsTheRightMethodAndBody(int status, string method, string expectedMethod, string expectedBody)
    {
        var echo = await EchoAsync(Request(method, Redirect(status, "/echo")));

        echo.GetProperty("method").GetString().ShouldBe(expectedMethod);
        echo.GetProperty("body").GetString().ShouldBe(expectedBody);
        echo.GetProperty("contentType").GetString().ShouldBe(expectedBody == "" ? null : "application/json; charset=utf-8");
    }

    [Fact(DisplayName = "A redirect within the same origin keeps every header")]
    public async Task SameOrigin_KeepsHeaders()
    {
        var echo = await EchoAsync(Request("GET", Redirect(302, "/echo"),
            ("Authorization", "Bearer abc"), ("X-Api-Key", "abc"), ("Cookie", "typed=1"), ("X-Tenant", "acme")));

        Header(echo, "Authorization").ShouldBe("Bearer abc");
        Header(echo, "X-Api-Key").ShouldBe("abc");
        Header(echo, "X-Tenant").ShouldBe("acme");
        Header(echo, "Cookie").ShouldBe("typed=1; hop=1");
    }

    [Theory(DisplayName = "A redirect to another origin leaves credentials behind and keeps the rest")]
    [InlineData(302)]
    [InlineData(307)]
    public async Task OtherOrigin_LosesCredentials(int status)
    {
        var echo = await EchoAsync(Request("POST", Redirect(status, $"{_host.OtherOrigin}/echo"),
            ("Authorization", "Bearer abc"), ("Proxy-Authorization", "Basic abc"), ("x-api-key", "abc"), ("X-Auth-Token", "abc"),
            ("X-Access-Passphrase", "abc"), ("X-Access-Sign", "abc"), ("X-Bearer", "abc"), ("X-Pwd", "abc"),
            ("Cookie", "typed=1"), ("Host", "typed.example"), ("X-Tenant", "acme"), ("User-Agent", "typed-agent")));

        foreach (var name in new[] { "Authorization", "Proxy-Authorization", "X-Api-Key", "X-Auth-Token", "Cookie", "X-Access-Passphrase", "X-Access-Sign", "X-Bearer", "X-Pwd" })
            Header(echo, name).ShouldBeNull();
        Header(echo, "Host").ShouldBe(new Uri(_host.OtherOrigin).Authority);
        Header(echo, "X-Tenant").ShouldBe("acme");
        Header(echo, "User-Agent").ShouldBe("typed-agent");
    }

    [Theory(DisplayName = "The credential from the authentication panel stays with its origin, whatever its header is called")]
    [InlineData("/echo", "abc")]
    [InlineData("other", null)]
    public async Task PanelCredential_StaysWithItsOrigin(string to, string? expected)
    {
        _services.Settings.DefaultUserAgent = "siren-test";
        _services.Authentication.AuthType = AuthenticationType.ApiKey;
        _services.Authentication.AuthParams = new() { ["apiKeyName"] = "X-Plain-Name", ["apiKeyValue"] = "abc" };

        var echo = await EchoAsync(Request("GET", Redirect(302, to == "other" ? $"{_host.OtherOrigin}/echo" : to)));

        Header(echo, "X-Plain-Name").ShouldBe(expected);
        Header(echo, "User-Agent").ShouldBe("siren-test");
    }

    [Fact(DisplayName = "Credentials do not come back when a redirect returns to the first origin")]
    public async Task ReturningRedirect_StaysWithoutCredentials()
    {
        var back = $"{_host.OtherOrigin}/redirect?status=302&to={Uri.EscapeDataString($"{_host.BaseUrl}/echo")}";

        var echo = await EchoAsync(Request("GET", Redirect(302, back), ("Authorization", "Bearer abc")));

        Header(echo, "Authorization").ShouldBeNull();
        Header(echo, "Cookie").ShouldBe("hop=1");
    }

    [Fact(DisplayName = "A cookie the server renews in a redirect replaces the typed one")]
    public async Task RenewedCookie_ReplacesTheTypedOne()
    {
        var echo = await EchoAsync(Request("GET", Redirect(302, "/echo"), ("Cookie", "hop=typed; other=1")));

        Header(echo, "Cookie").ShouldBe("other=1; hop=1");
    }

    [Theory(DisplayName = "A typed cookie stays when the one set in the redirect does not apply")]
    [InlineData("hop=new; Secure", "hop=typed")]
    [InlineData("hop=new; Path=/elsewhere", "hop=typed")]
    [InlineData("hop=new; Domain=other.example", "hop=typed")]
    [InlineData("hop=; Path=/; Max-Age=0", null)]
    public async Task RenewedCookieThatDoesNotApply_LeavesTheTypedOne(string setCookie, string? expected)
    {
        var url = $"{Redirect(302, "/echo")}&cookie={Uri.EscapeDataString(setCookie)}";

        Header(await EchoAsync(Request("GET", url, ("Cookie", "hop=typed"))), "Cookie").ShouldBe(expected);
    }

    [Fact(DisplayName = "A cookie from the authentication panel is kept within its origin, and shown with the others")]
    public async Task PanelCookie_IsKept()
    {
        _services.Authentication.AuthType = AuthenticationType.ApiKey;
        _services.Authentication.AuthParams = new() { ["apiKeyName"] = "Cookie", ["apiKeyValue"] = "session=abc" };

        Header(await EchoAsync(Request("GET", Redirect(302, "/echo"))), "Cookie").ShouldBe("session=abc; hop=1");
        Header(await EchoAsync(Request("GET", Redirect(302, $"{_host.OtherOrigin}/echo"))), "Cookie").ShouldBeNull();

        var shown = await _services.SendAsync(Request("GET", $"{_host.BaseUrl}/echo"));
        shown.ActualRequestHeaders["Cookie"].ShouldBe("hop=1; session=abc");
    }

    [Fact(DisplayName = "Redirects stop at the limit and show the last one")]
    public async Task EndlessRedirect_Stops()
    {
        var before = _host.RedirectsServed;

        var result = await _services.SendAsync(Request("GET", $"{_host.BaseUrl}/redirect?status=302&to=self"));

        result.StatusCode.ShouldBe(302);
        (_host.RedirectsServed - before).ShouldBe(51);
    }

    [Theory(DisplayName = "A redirect that leads nowhere usable is shown as it came")]
    [InlineData("status=302")]
    [InlineData("status=302&to=ftp%3A%2F%2Ffiles.example%2F")]
    [InlineData("status=302&to=http%3A%2F%2F")]
    [InlineData("status=304&to=%2Fecho")]
    public async Task UnusableRedirect_IsShown(string query)
    {
        var result = await _services.SendAsync(Request("GET", $"{_host.BaseUrl}/redirect?{query}"));

        result.Error.ShouldBeNull();
        result.StatusCode.ShouldBe(int.Parse(query[7..10]));
    }

    [Theory(DisplayName = "The address a redirect leads to is worked out from the one it came from")]
    [InlineData("https://a.example/x/y#part", "z", "https://a.example/x/z#part")]
    [InlineData("https://a.example/x#part", "https://b.example/#other", "https://b.example/#other")]
    [InlineData("https://a.example/x", "//b.example/z", "https://b.example/z")]
    [InlineData("http://a.example/x", "https://a.example/x", "https://a.example/x")]
    [InlineData("https://a.example/x", "http://a.example/x", null)]
    public void Target_IsResolved(string from, string location, string? expected)
    {
        var response = new HttpResponseMessage(System.Net.HttpStatusCode.Found);
        response.Headers.TryAddWithoutValidation("Location", location);

        Redirects.TargetOf(response, new Uri(from))?.AbsoluteUri.ShouldBe(expected);
        (Redirects.TargetOf(response, new Uri(from)) is null).ShouldBe(expected is null);
    }

    [Theory(DisplayName = "An origin is a scheme, a host and a port")]
    [InlineData("https://a.example/x", "https://A.example:443/y", true)]
    [InlineData("http://a.example/", "https://a.example/", false)]
    [InlineData("https://a.example/", "https://a.example:8443/", false)]
    [InlineData("https://a.example/", "https://api.a.example/", false)]
    public void Origin_IsSchemeHostAndPort(string one, string other, bool same)
        => Redirects.IsSameOrigin(new Uri(one), new Uri(other)).ShouldBe(same);
}
