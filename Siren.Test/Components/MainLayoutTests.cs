using Bunit;
using Bunit.TestDoubles;
using Hermes.Blazor.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Mythetech.Framework.Components.CommandPalette;
using Mythetech.Framework.Infrastructure;
using Mythetech.Framework.Infrastructure.Initialization;
using Mythetech.Framework.Infrastructure.MessageBus;
using Mythetech.Framework.Infrastructure.Plugins;
using NSubstitute;
using Shouldly;
using Siren.Components;
using Siren.Components.AppContextPanel;
using Siren.Components.Configuration;
using Siren.Components.MockServer;
using Siren.Components.Shared;
using Siren.Components.Variables;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class MainLayoutTests : TestContext
{
    private static readonly Type[] Real =
        [typeof(App), typeof(FatalErrorBoundary), typeof(Routes), typeof(MainLayout), typeof(SirenErrorBoundary)];

    private readonly ILogger<FatalErrorBoundary> _fatalErrors = Substitute.For<ILogger<FatalErrorBoundary>>();

    public MainLayoutTests()
    {
        var variables = Substitute.For<IVariableService>();
        variables.GetVariables().Returns([]);
        variables.GetEnvironments().Returns([]);

        Services.AddSingleton(TestState.AppState());
        Services.AddSingleton(TestState.Settings());
        Services.AddSingleton(variables);
        Services.AddSingleton<VariableState>();
        Services.AddSingleton<PluginState>();
        Services.AddSingleton(new AppConfiguration());
        Services.AddSingleton(Substitute.For<IPluginAssetLoader>());
        Services.AddSingleton(Substitute.For<ILinkOpenService>());
        Services.AddSingleton(Substitute.For<IAsyncInitializationHost>());
        Services.AddSingleton(Substitute.For<IMessageBus>());
        Services.AddLogging();
        Services.AddSingleton(_fatalErrors);
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();

        // Only the layout, its routes and the boundaries are real; everything the layout holds has tests of its own
        ComponentFactories.AddStub(type => type.Namespace!.StartsWith("Siren.Components") && !Real.Contains(type));
        ComponentFactories.AddStub<HermesTitleBar>();
        ComponentFactories.AddStub<CommandPaletteHost>();
        ComponentFactories.AddStub<MudPopoverProvider>();
    }

    [Fact(DisplayName = "A page that throws leaves the side panel and title bar in place")]
    public void ThrowingPage_LeavesTheNavigationInPlace()
    {
        ComponentFactories.Add<Siren.Components.Index, AlwaysThrows>();

        var cut = RenderComponent<Routes>();

        cut.FindComponents<MudAlert>().Count.ShouldBe(1);
        cut.HasComponent<Stub<ContextPanel>>().ShouldBeTrue();
        cut.HasComponent<Stub<HermesTitleBar>>().ShouldBeTrue();
    }

    [Fact(DisplayName = "Going to another page after one throws shows that page")]
    public void NavigatingAwayFromAThrowingPage_ShowsTheNextPage()
    {
        ComponentFactories.Add<Siren.Components.Index, AlwaysThrows>();
        var cut = RenderComponent<Routes>();

        Services.GetRequiredService<NavigationManager>().NavigateTo("/mock-server");

        cut.FindComponents<MudAlert>().ShouldBeEmpty();
        cut.HasComponent<Stub<MockServerIndex>>().ShouldBeTrue();
    }

    [Fact(DisplayName = "Going to a page that throws too gives the message for it")]
    public void NavigatingToAnotherThrowingPage_GivesTheMessage()
    {
        ComponentFactories.Add<Siren.Components.Index, AlwaysThrows>();
        ComponentFactories.Add<MockServerIndex, AlwaysThrows>();
        var cut = RenderComponent<Routes>();

        Services.GetRequiredService<NavigationManager>().NavigateTo("/mock-server");

        cut.FindComponents<MudAlert>().Count.ShouldBe(1);
    }

    [Fact(DisplayName = "An error outside the page is logged and still brings up the reload message")]
    public void ThrowingOutsideThePage_IsLoggedAndStaysFatal()
    {
        ComponentFactories.Add<ContextPanel, AlwaysThrows>();

        var failure = Should.Throw<InvalidOperationException>(() => RenderComponent<App>());

        _fatalErrors.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .ShouldHaveSingleItem()
            .GetArguments().ShouldSatisfyAllConditions(
                arguments => arguments[0].ShouldBe(LogLevel.Error),
                arguments => arguments[3].ShouldBe(failure));
    }
}
