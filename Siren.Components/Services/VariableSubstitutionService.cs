using Microsoft.Extensions.Logging;
using Siren.Components.Variables;

namespace Siren.Components.Services;

public class VariableSubstitutionService : IVariableSubstitutionService
{
    private readonly IVariableService _variableService;
    private readonly IEnumerable<IVariableValueResolver> _resolvers;
    private readonly ILogger<VariableSubstitutionService>? _logger;

    private const string SecretMask = "********";

    public VariableSubstitutionService(
        IVariableService variableService,
        IEnumerable<IVariableValueResolver> resolvers,
        ILogger<VariableSubstitutionService>? logger = null)
    {
        _variableService = variableService;
        _resolvers = resolvers;
        _logger = logger;
    }

    /// <inheritdoc />
    public string SubstituteVariables(string input, string? environment = null)
    {
        if (string.IsNullOrEmpty(input))
            return input;

        var variables = VariableScope.For(_variableService.GetVariables(), environment);

        // A reference that needs a resolver, like {{$timestamp}}, is left for the async method
        return VariableReferences.Replace(input, reference =>
            !reference.Name.StartsWith('$') && variables.TryGetValue(reference.Name, out var variable)
                ? variable.Value
                : input.Substring(reference.Start, reference.Length));
    }

    /// <inheritdoc />
    public async Task<SubstitutionResult> SubstituteVariablesAsync(
        string input,
        string? environment = null,
        bool maskSecrets = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(input))
            return SubstitutionResult.Ok(input);

        var variables = VariableScope.For(_variableService.GetVariables(), environment);

        var errors = new List<string>();
        var hasSecrets = false;
        var result = input;

        var replacements = new Dictionary<string, string>();

        foreach (var reference in VariableReferences.Find(input))
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            var fullMatch = input.Substring(reference.Start, reference.Length);
            var variableName = reference.Name;

            // Skip if we've already processed this exact match
            if (replacements.ContainsKey(fullMatch))
                continue;

            string resolvedValue;

            // Check if it's a direct dynamic variable reference like {{$timestamp}}
            if (variableName.StartsWith('$'))
            {
                var resolution = await ResolveValueAsync(variableName, cancellationToken);
                if (!resolution.Success)
                {
                    errors.Add(resolution.ErrorMessage ?? $"Failed to resolve {variableName}");
                }
                if (resolution.IsSecret)
                {
                    hasSecrets = true;
                    resolvedValue = maskSecrets ? SecretMask : resolution.ResolvedValue;
                }
                else
                {
                    resolvedValue = resolution.ResolvedValue;
                }
            }
            // Check if it's a named variable
            else if (variables.TryGetValue(variableName, out var variable))
            {
                var variableValue = variable.Value;

                // Check if the variable value needs resolution (secret or dynamic)
                if (variableValue.StartsWith('$'))
                {
                    var resolution = await ResolveValueAsync(variableValue, cancellationToken);
                    if (!resolution.Success)
                    {
                        errors.Add(resolution.ErrorMessage ?? $"Failed to resolve variable '{variableName}'");
                    }
                    if (resolution.IsSecret || variable.Secret)
                    {
                        hasSecrets = true;
                        resolvedValue = maskSecrets ? SecretMask : resolution.ResolvedValue;
                    }
                    else
                    {
                        resolvedValue = resolution.ResolvedValue;
                    }
                }
                else
                {
                    // Plain value - check if variable is marked as secret
                    if (variable.Secret)
                    {
                        hasSecrets = true;
                        resolvedValue = maskSecrets ? SecretMask : variableValue;
                    }
                    else
                    {
                        resolvedValue = variableValue;
                    }
                }
            }
            else
            {
                // Variable not found - leave as is
                resolvedValue = fullMatch;
            }

            replacements[fullMatch] = resolvedValue;
        }

        // Apply all replacements
        foreach (var (placeholder, replacement) in replacements)
        {
            result = result.Replace(placeholder, replacement);
        }

        return new SubstitutionResult(result, hasSecrets, errors);
    }

    /// <summary>
    /// Resolves a value using the registered resolvers
    /// </summary>
    private async Task<VariableResolutionResult> ResolveValueAsync(
        string value,
        CancellationToken cancellationToken)
    {
        foreach (var resolver in _resolvers)
        {
            if (resolver.CanResolve(value))
            {
                try
                {
                    return await resolver.ResolveAsync(value, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Resolver {ResolverType} failed for value {Value}",
                        resolver.GetType().Name, value);
                    return VariableResolutionResult.Fail(
                        $"[ERROR:{value}]",
                        $"Resolver failed: {ex.Message}"
                    );
                }
            }
        }

        // No resolver could handle this value - return as-is
        return VariableResolutionResult.Ok(value);
    }
}
