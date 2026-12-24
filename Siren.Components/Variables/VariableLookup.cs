namespace Siren.Components.Variables;

/// <summary>
/// What sending does with a <c>{{name}}</c>.
/// </summary>
public enum VariableOutcome
{
    /// <summary>Its value is put in its place.</summary>
    Filled,

    /// <summary>It is sent as it is, because nothing in the active environment has that name.</summary>
    NotDefined,

    /// <summary>It is sent as it is, because no environment is active.</summary>
    NoEnvironment
}

/// <summary>
/// What a variable's name stands for at the moment.
/// </summary>
/// <param name="Name">The name, as the variable spells it.</param>
/// <param name="Outcome">What sending does with it.</param>
/// <param name="Value">Its value, masked for a secret and an example for one made at send time.</param>
/// <param name="Source">Where it comes from, such as its environment.</param>
public sealed record VariableMeaning(
    string Name,
    VariableOutcome Outcome,
    string? Value = null,
    string? Source = null,
    bool IsSecret = false,
    bool IsDynamic = false);

/// <summary>
/// Says what the variables in a text stand for in the active environment, by the same rules sending goes by.
/// </summary>
public sealed class VariableLookup : IDisposable
{
    private const string SecretMask = "********";
    private const string SecretPrefix = "$secret:";

    private readonly VariableState _variables;
    private readonly SirenAppState _app;

    public VariableLookup(VariableState variables, SirenAppState app)
    {
        _variables = variables;
        _app = app;
        _variables.StateChanged += NotifyChanged;
        _app.OnActiveEnvironmentChanged += HandleEnvironmentChanged;
    }

    /// <summary>
    /// Raised when a name may stand for something else than before.
    /// </summary>
    public event Action? Changed;

    public string? Environment => _app.ActiveEnvironment;

    public VariableMeaning Find(string name)
    {
        if (name.StartsWith('$'))
            return FindBuiltIn(name);

        if (VariableScope.For(_variables.Variables, Environment).TryGetValue(name, out var variable))
            return Describe(variable, VariableOutcome.Filled);

        return new VariableMeaning(name, string.IsNullOrEmpty(Environment) ? VariableOutcome.NoEnvironment : VariableOutcome.NotDefined);
    }

    /// <summary>
    /// Every name worth offering: the ones the active environment sees, or all of them while none is active, and
    /// the ones made at send time.
    /// </summary>
    public IReadOnlyList<VariableMeaning> All()
    {
        var hasEnvironment = !string.IsNullOrEmpty(Environment);
        var variables = hasEnvironment
            ? VariableScope.For(_variables.Variables, Environment).Values
            : _variables.Variables.OrderByDescending(v => v.Group == VariableGroups.SystemGroup)
                .DistinctBy(v => v.Key, StringComparer.OrdinalIgnoreCase);

        return
        [
            .. variables.Where(v => !v.Key.StartsWith('$') && VariableReferences.IsUsable(v.Key))
                .Select(v => Describe(v, hasEnvironment ? VariableOutcome.Filled : VariableOutcome.NoEnvironment)),
            .. DynamicVariableResolver.GetVariableInfos().Select(Describe)
        ];
    }

    private static VariableMeaning FindBuiltIn(string name)
    {
        if (name.StartsWith(SecretPrefix, StringComparison.OrdinalIgnoreCase))
            return new VariableMeaning(name, VariableOutcome.Filled, SecretMask, "Secret manager", IsSecret: true);

        return DynamicVariableResolver.GetVariableInfos()
                .FirstOrDefault(info => string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase)) is { } info
            ? Describe(info)
            : new VariableMeaning(name, VariableOutcome.NotDefined);
    }

    private static VariableMeaning Describe(DynamicVariableInfo info)
        => new(info.Name, VariableOutcome.Filled, info.ExampleOutput, info.Description, IsDynamic: true);

    private static VariableMeaning Describe(Variable variable, VariableOutcome outcome)
    {
        var isSecret = variable.Secret || variable.Value.StartsWith(SecretPrefix, StringComparison.OrdinalIgnoreCase);
        var isDynamic = DynamicVariableResolver.SupportedVariables.Contains(variable.Value, StringComparer.OrdinalIgnoreCase);
        return new VariableMeaning(variable.Key, outcome, isSecret ? SecretMask : variable.Value, variable.Group, isSecret, isDynamic);
    }

    private void HandleEnvironmentChanged(string? environment) => NotifyChanged();

    private void NotifyChanged() => Changed?.Invoke();

    public void Dispose()
    {
        _variables.StateChanged -= NotifyChanged;
        _app.OnActiveEnvironmentChanged -= HandleEnvironmentChanged;
    }
}
