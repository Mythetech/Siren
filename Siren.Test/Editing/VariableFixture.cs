using NSubstitute;
using Siren.Components;
using Siren.Components.Variables;
using Siren.Test.Infrastructure;

namespace Siren.Test.Editing;

/// <summary>
/// Variables in a Development environment, which is active, and in Global.
/// </summary>
internal sealed class VariableFixture
{
    public const string Environment = "Development";

    private readonly List<Variable> _variables =
    [
        Variable.Create("host", "dev.example.com", group: Environment),
        Variable.Create("token", "hunter2", isSecret: true, group: Environment),
        Variable.Create("region", "eu", group: VariableGroups.SystemGroup)
    ];

    public VariableFixture()
    {
        var service = Substitute.For<IVariableService>();
        service.GetVariables().Returns(_ => [.. _variables]);
        App.ActiveEnvironment = Environment;
        State = new VariableState(service);
        Lookup = new VariableLookup(State, App);
    }

    public SirenAppState App { get; } = TestState.AppState();

    public VariableState State { get; }

    public VariableLookup Lookup { get; }

    public void Define(string key, string value)
    {
        var variable = Variable.Create(key, value, group: Environment);
        _variables.Add(variable);
        State.CreateVariable(variable);
    }
}
