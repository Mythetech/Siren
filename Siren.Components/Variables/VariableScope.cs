namespace Siren.Components.Variables;

/// <summary>
/// Works out which variables an environment sees.
/// </summary>
public static class VariableScope
{
    /// <summary>
    /// The environment a mock response is filled in from while none is active.
    /// </summary>
    public static string MockFallback => VariableGroups.SystemGroup;

    /// <summary>
    /// The variables by name, ignoring case, with the environment's own ahead of Global's. Empty without an environment.
    /// </summary>
    public static IReadOnlyDictionary<string, Variable> For(IEnumerable<Variable> variables, string? environment)
    {
        var scope = new Dictionary<string, Variable>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(environment))
            return scope;

        foreach (var variable in variables.Where(v => IsIn(v, VariableGroups.SystemGroup)))
            scope[variable.Key] = variable;

        foreach (var variable in variables.Where(v => IsIn(v, environment)))
            scope[variable.Key] = variable;

        return scope;
    }

    private static bool IsIn(Variable variable, string group)
        => string.Equals(variable.Group, group, StringComparison.OrdinalIgnoreCase);
}
