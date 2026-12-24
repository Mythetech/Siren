using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Mythetech.Editor;
using NSubstitute;
using Shouldly;
using Siren.Components.MockServer;
using Siren.Components.MockServer.Models;
using Siren.Components.Shared;
using Siren.Components.Variables;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class MockServerEditTests : TestContext
{
    private readonly IMockServerService _service = Substitute.For<IMockServerService>();

    private readonly MockServerConfiguration _configuration = new()
    {
        Endpoints =
        [
            new MockEndpoint { Name = "Users", RoutePattern = "/users", Priority = 2 },
            new MockEndpoint
            {
                Name = "Orders",
                RoutePattern = "/orders",
                Priority = 1,
                Response = new MockResponse { Headers = new Dictionary<string, string> { ["Content-Type"] = "text/html" } }
            }
        ],
    };

    public MockServerEditTests()
    {
        _service.GetConfiguration(_configuration.Id).Returns(_configuration);
        _service.GetConfigurations().Returns([_configuration]);
        var variables = Substitute.For<IVariableService>();
        variables.GetVariables().Returns([]);

        Services.AddLogging();
        Services.AddSingleton(variables);
        Services.AddSingleton<VariableState>();
        this.AddRequestTabs();
        Services.AddSingleton(new MockServerState(_service));
        this.AddEditors();
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
    }

    private IRenderedComponent<MockServerEdit> Render() => RenderComponent<MockServerEdit>(p => p.Add(x => x.Id, _configuration.Id));

    private static MtCodeEditor Editor(IRenderedComponent<MockServerEdit> cut) => cut.FindComponent<MtCodeEditor>().Instance;

    private static void Type(IRenderedComponent<MockServerEdit> cut, string text)
    {
        var document = Editor(cut).Document.ShouldNotBeNull();
        document.Edit("test", 0, document.Text.Length, text);
    }

    private static async Task ClickAsync(IRenderedComponent<MockServerEdit> cut, string tooltip)
    {
        var button = cut.FindComponents<SirenIconButton>().First(b => b.Instance.Tooltip == tooltip);
        await cut.InvokeAsync(() => button.Instance.OnClick.InvokeAsync(new MouseEventArgs()));
    }

    [Fact(DisplayName = "Saving stores the body typed for every endpoint")]
    public async Task Save_StoresEveryBody()
    {
        string[]? saved = null;
        _service.When(s => s.SaveConfiguration(_configuration)).Do(_ => saved = [.. _configuration.Endpoints.Select(e => e.Response.Body)]);
        var cut = Render();
        Type(cut, "users");
        await cut.FindAll(".endpoint-item")[1].ClickAsync(new MouseEventArgs());
        Type(cut, "orders");

        await ClickAsync(cut, "Save");

        saved.ShouldBe(["users", "orders"]);
    }

    [Fact(DisplayName = "Starting the server stores the body first")]
    public async Task Start_StoresTheBody()
    {
        string? saved = null;
        _service.When(s => s.SaveConfiguration(_configuration)).Do(_ => saved = _configuration.Endpoints[0].Response.Body);
        var cut = Render();
        Type(cut, "users");

        await ClickAsync(cut, "Start Server");

        saved.ShouldBe("users");
    }

    [Fact(DisplayName = "Deleting an endpoint closes its document and leaves the others as they are")]
    public async Task Delete_ClosesOnlyItsDocument()
    {
        var cut = Render();
        Type(cut, "users");
        var users = Editor(cut).Document.ShouldNotBeNull();
        await cut.FindAll(".endpoint-item")[1].ClickAsync(new MouseEventArgs());
        Type(cut, "orders");
        var orders = Editor(cut).Document.ShouldNotBeNull();

        await cut.FindAll(".endpoint-item")[0].QuerySelector("button").ShouldNotBeNull().ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() => users.IsClosed.ShouldBeTrue());
        Editor(cut).Document.ShouldBeSameAs(orders);
        orders.Text.ShouldBe("orders");
        orders.IsClosed.ShouldBeFalse();
    }

    [Theory(DisplayName = "A document closes on the UI thread while it is followed, with its endpoint and with the page")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UiThread_ClosesDocuments(bool delete)
    {
        var page = RenderComponent<Removable>(p => p.AddChildContent<MockServerEdit>(edit => edit.Add(x => x.Id, _configuration.Id)));
        Task followed;
        var deleting = Task.CompletedTask;
        using (new UiThreadContext())
        {
            followed = page.FindComponent<MtCodeEditor>().Instance.Document.ShouldNotBeNull().FollowAsync();
            if (delete)
                deleting = page.FindAll(".endpoint-item")[0].QuerySelector("button").ShouldNotBeNull().ClickAsync(new MouseEventArgs());
            else
                page.SetParametersAndRender(p => p.Add(x => x.IsRemoved, true));
        }

        await Task.WhenAll(deleting, followed).WaitAsync(TimeSpan.FromSeconds(10));
        Renderer.UnhandledException.IsCompleted.ShouldBeFalse();
    }

    [Fact(DisplayName = "An endpoint has its own document, in the language of its content type")]
    public async Task Endpoint_HasItsOwnDocument()
    {
        var cut = Render();
        var users = Editor(cut).Document;
        Editor(cut).Language.ShouldBe(EditorLanguage.Json);

        await cut.FindAll(".endpoint-item")[1].ClickAsync(new MouseEventArgs());

        Editor(cut).Document.ShouldNotBeSameAs(users);
        Editor(cut).Language.ShouldBe(EditorLanguage.Html);
        await cut.FindAll(".endpoint-item")[0].ClickAsync(new MouseEventArgs());
        Editor(cut).Document.ShouldBeSameAs(users);
    }
}
