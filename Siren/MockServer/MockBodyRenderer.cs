using Microsoft.Extensions.Logging;
using Siren.Components;
using Siren.Components.Services;
using Siren.Components.Variables;

namespace Siren.MockServer;

/// <summary>
/// Fills in the variables of a mock response's body, the way a request's are.
/// </summary>
public class MockBodyRenderer(
    IVariableSubstitutionService variables,
    SirenAppState app,
    ILogger<MockBodyRenderer> logger)
{
    public async Task<string> RenderAsync(string body)
    {
        // A mock has no request to take an environment from, so without an active one it still gets Global's
        var environment = string.IsNullOrEmpty(app.ActiveEnvironment) ? VariableGroups.SystemGroup : app.ActiveEnvironment;
        var result = await variables.SubstituteVariablesAsync(body, environment);

        if (result.HasErrors)
            logger.LogWarning("Some variables of a mock response could not be filled in: {Errors}", string.Join("; ", result.Errors));

        return result.Value;
    }
}
