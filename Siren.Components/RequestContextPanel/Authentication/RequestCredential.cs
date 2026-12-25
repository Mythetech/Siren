using System.Text;

namespace Siren.Components.RequestContextPanel.Authentication;

/// <summary>
/// The header that authentication adds to a request, with its variables filled in.
/// </summary>
public sealed class RequestCredential
{
    private const string AuthorizationHeader = "Authorization";

    private RequestCredential(string headerName, string? scheme, string parameter)
    {
        HeaderName = headerName;
        Scheme = scheme;
        Parameter = parameter;
    }

    public string HeaderName { get; }

    /// <summary>
    /// The scheme of an Authorization header, or null for a header that is only a key.
    /// </summary>
    public string? Scheme { get; }

    public string Parameter { get; }

    public string HeaderValue => Scheme is null ? Parameter : $"{Scheme} {Parameter}";

    /// <summary>
    /// Builds the credential from what the user entered, or returns null when there is nothing to send.
    /// </summary>
    /// <param name="resolve">Fills in the variables of one entered value</param>
    public static async Task<RequestCredential?> CreateAsync(
        AuthenticationType type,
        IReadOnlyDictionary<string, string> parameters,
        Func<string, Task<string>> resolve)
    {
        string Entered(string name) => parameters.GetValueOrDefault(name) ?? "";

        switch (type)
        {
            case AuthenticationType.Bearer when Entered("token") is { Length: > 0 } token:
                return new RequestCredential(AuthorizationHeader, "Bearer", await resolve(token));

            case AuthenticationType.Basic when Entered("username") + Entered("password") != "":
                var userAndPassword = $"{await resolve(Entered("username"))}:{await resolve(Entered("password"))}";
                return new RequestCredential(AuthorizationHeader, "Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(userAndPassword)));

            case AuthenticationType.ApiKey when !string.IsNullOrWhiteSpace(Entered("apiKeyName")) && Entered("apiKeyValue") is { Length: > 0 } key:
                return new RequestCredential(await resolve(Entered("apiKeyName")), null, await resolve(key));

            default:
                return null;
        }
    }
}
