using NSubstitute;
using Shouldly;
using Siren.Components;
using Siren.Components.Variables;
using Siren.Test.Infrastructure;

namespace Siren.Test.Services;

public class VariableLookupTests
{
    private const string Dev = "Development";

    private readonly List<Variable> _variables = [];
    private readonly IVariableService _service = Substitute.For<IVariableService>();
    private readonly VariableState _state;
    private readonly SirenAppState _app = TestState.AppState();
    private readonly VariableLookup _lookup;

    public VariableLookupTests()
    {
        _service.GetVariables().Returns(_ => [.. _variables]);
        _state = new VariableState(_service);
        _lookup = new VariableLookup(_state, _app);
        _app.ActiveEnvironment = Dev;
    }

    private void Define(string key, string value, string group = Dev, bool secret = false)
        => _variables.Add(Variable.Create(key, value, secret, group));

    [Fact(DisplayName = "The active environment's value wins over Global's")]
    public void Find_PrefersTheActiveEnvironment()
    {
        Define("host", "dev.example.com");
        Define("host", "example.com", VariableGroups.SystemGroup);

        var meaning = _lookup.Find("HOST");

        meaning.Outcome.ShouldBe(VariableOutcome.Filled);
        meaning.Value.ShouldBe("dev.example.com");
        meaning.Source.ShouldBe(Dev);
    }

    [Fact(DisplayName = "A name only another environment has is not defined")]
    public void Find_OtherEnvironment_IsNotDefined()
    {
        Define("host", "example.com", "Production");

        _lookup.Find("host").Outcome.ShouldBe(VariableOutcome.NotDefined);
    }

    [Fact(DisplayName = "Without an active environment a defined name is not filled in")]
    public void Find_WithoutEnvironment_SaysSo()
    {
        Define("host", "example.com", VariableGroups.SystemGroup);
        _app.ActiveEnvironment = null;

        _lookup.Find("host").Outcome.ShouldBe(VariableOutcome.NoEnvironment);
        _lookup.Find("$uuid").Outcome.ShouldBe(VariableOutcome.Filled);
    }

    [Fact(DisplayName = "The value of a secret is never given out")]
    public void Find_Secret_IsMasked()
    {
        Define("token", "hunter2", secret: true);
        Define("key", "$secret:vault-key");

        _lookup.Find("token").ShouldSatisfyAllConditions(
            m => m.IsSecret.ShouldBeTrue(),
            m => m.Value.ShouldBe("********"));
        _lookup.Find("key").ShouldSatisfyAllConditions(
            m => m.IsSecret.ShouldBeTrue(),
            m => m.Value.ShouldBe("********"));
        _lookup.Find("$secret:vault-key").IsSecret.ShouldBeTrue();
    }

    [Fact(DisplayName = "A value made at send time is dynamic, however it is written")]
    public void Find_Dynamic()
    {
        Define("id", "$uuid");
        Define("price", "$5");

        _lookup.Find("$uuid").IsDynamic.ShouldBeTrue();
        _lookup.Find("id").IsDynamic.ShouldBeTrue();
        _lookup.Find("price").IsDynamic.ShouldBeFalse();
        _lookup.Find("$nothing").Outcome.ShouldBe(VariableOutcome.NotDefined);
    }

    [Fact(DisplayName = "The list holds each usable name once, then the dynamic ones")]
    public void All_ListsUsableNames()
    {
        Define("host", "dev.example.com");
        Define("Host", "example.com", VariableGroups.SystemGroup);
        Define("api-key", "never filled in");
        Define("region", "eu", "Production");

        var all = _lookup.All();

        all.Select(m => m.Name).Where(name => !name.StartsWith('$')).ShouldBe(["host"]);
        all.ShouldContain(m => m.Name == "$uuid" && m.IsDynamic);
    }

    [Fact(DisplayName = "Without an active environment the list still offers every name")]
    public void All_WithoutEnvironment_OffersEveryName()
    {
        Define("region", "eu", "Production");
        Define("host", "example.com", VariableGroups.SystemGroup);
        _app.ActiveEnvironment = null;

        _lookup.All().Select(m => m.Name).ShouldContain("region");
        _lookup.All().Select(m => m.Name).ShouldContain("host");
    }

    [Fact(DisplayName = "It says when a name may stand for something else")]
    public void Changed_FollowsVariablesAndEnvironment()
    {
        var changes = 0;
        _lookup.Changed += () => changes++;

        _state.CreateVariable(Variable.Create("host", "example.com"));
        _app.ActiveEnvironment = "Production";

        changes.ShouldBe(2);
    }
}
