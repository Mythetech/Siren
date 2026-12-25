using System.Net;

namespace Siren.Components.Services;

/// <summary>
/// Where a redirect leads, and what goes along. Methods and limits are those of .NET and the Fetch standard.
/// </summary>
public static class Redirects
{
    public const int Limit = 50;

    // Headers that Siren adds itself and that say nothing about the user
    private static readonly string[] OwnHeaders = ["User-Agent", "x-siren-request-id"];

    // Parts of the names that servers give to headers with credentials
    private static readonly string[] CredentialWords =
        ["auth", "bearer", "cookie", "credential", "jwt", "key", "pass", "pwd", "secret", "session", "sign", "token"];

    /// <summary>
    /// The address to send to next, or null when the response is not a redirect that can be followed.
    /// </summary>
    public static Uri? TargetOf(HttpResponseMessage response, Uri from)
    {
        if (response.StatusCode is not (HttpStatusCode.MultipleChoices or HttpStatusCode.MovedPermanently or HttpStatusCode.Found
            or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
            return null;

        if (response.Headers.Location is not { } location || !Uri.TryCreate(from, location, out var target))
            return null;

        // Never from a secure connection to an open one
        if (target.Scheme != Uri.UriSchemeHttps && (target.Scheme != Uri.UriSchemeHttp || from.Scheme == Uri.UriSchemeHttps))
            return null;

        return target.Fragment == "" && from.Fragment != "" ? new Uri(target.AbsoluteUri + from.Fragment) : target;
    }

    public static HttpMethod MethodAfter(HttpStatusCode status, HttpMethod method) => status switch
    {
        HttpStatusCode.SeeOther when method != HttpMethod.Head => HttpMethod.Get,
        HttpStatusCode.MultipleChoices or HttpStatusCode.MovedPermanently or HttpStatusCode.Found when method == HttpMethod.Post => HttpMethod.Get,
        _ => method,
    };

    public static bool IsSameOrigin(Uri one, Uri other)
        => Uri.Compare(one, other, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0;

    /// <summary>
    /// The values of a header that may go to another origin: what the user typed, unless its name says it is a credential.
    /// </summary>
    public static IEnumerable<string> ValuesForAnotherOrigin(string name, IEnumerable<string> sent, IReadOnlyList<string> typed)
    {
        if (name.Equals("Host", StringComparison.OrdinalIgnoreCase)
            || CredentialWords.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)))
            return [];

        return typed.Count == 0 && OwnHeaders.Contains(name, StringComparer.OrdinalIgnoreCase) ? sent : typed;
    }
}
