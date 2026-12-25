using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Siren.Components;
using Siren.Components.Http;
using Siren.Components.Http.Models;
using Siren.Components.RequestContextPanel;
using Siren.Components.Services;
using Siren.Components.Shared;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class CookiePanelTests : TestContext
{
    [Fact(DisplayName = "The panel lists the cookies the request sent, not every stored one")]
    public void RequestCookies_AreTheOnesSent()
    {
        var cookies = new CookieService();
        cookies.SaveCookie(new System.Net.Cookie("elsewhere", "1", "/", "other.example"));
        Services.AddSingleton<ICookieService>(cookies);
        Services.AddLogging();
        var tabs = this.AddRequestTabs();
        this.AddEditors();
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
        tabs.Active.Response = new RequestResult { ActualRequestHeaders = new() { ["Cookie"] = "sid=1; theme=a=b" } };

        var cut = RenderComponent<CookiePanel>();

        cut.FindComponents<SirenText>().Select(text => text.Find("*").TextContent.Trim())
            .ShouldBe(["Request Cookies", "sid", "theme", "Response Cookies"]);
    }
}
