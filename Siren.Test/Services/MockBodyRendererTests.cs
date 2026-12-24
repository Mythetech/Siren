using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Siren.Components;
using Siren.Components.Services;
using Siren.Components.Variables;
using Siren.MockServer;
using Siren.Test.Infrastructure;

namespace Siren.Test.Services;

public class MockBodyRendererTests
{
    private readonly SirenAppState _app = TestState.AppState();
    private readonly MockBodyRenderer _renderer;

    public MockBodyRendererTests()
    {
        var variables = Substitute.For<IVariableService>();
        variables.GetVariables().Returns(
        [
            Variable.Create("name", "Global name"),
            Variable.Create("name", "Dev name", group: "Development")
        ]);

        _renderer = new MockBodyRenderer(
            new VariableSubstitutionService(variables, [new DynamicVariableResolver()]), _app, NullLogger<MockBodyRenderer>.Instance);
    }

    [Fact(DisplayName = "A mock body takes the active environment's values")]
    public async Task ActiveEnvironment_FillsIn()
    {
        _app.ActiveEnvironment = "Development";

        (await _renderer.RenderAsync("""{"name":"{{name}}"}""")).ShouldBe("""{"name":"Dev name"}""");
    }

    [Fact(DisplayName = "Without an active environment a mock body takes Global's values")]
    public async Task NoEnvironment_FillsInFromGlobal()
        => (await _renderer.RenderAsync("{{name}}")).ShouldBe("Global name");

    [Fact(DisplayName = "A mock body can hold values made as it is served")]
    public async Task Dynamic_IsFilledIn()
        => Guid.TryParse(await _renderer.RenderAsync("{{$uuid}}"), out _).ShouldBeTrue();
}
