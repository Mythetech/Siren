using Siren.Components.History;
using Siren.Components.Http.Models;

namespace Siren.Components.Http.Comparison;

/// <summary>
/// The request a response answered and when it arrived.
/// </summary>
/// <param name="RequestUri">The URL as it was sent, with its variables filled in</param>
public sealed record ResponseOrigin(string Method, string RequestUri, DateTimeOffset ReceivedAt);

/// <summary>
/// A response that a newer one can be compared with.
/// </summary>
public sealed record ReceivedResponse(RequestResult Result, ResponseOrigin? Origin)
{
    /// <summary>
    /// Returns null for a record that was saved without its response.
    /// </summary>
    public static ReceivedResponse? From(HistoryRecord record) => record.Response is { } response
        ? new(response, new(record.HttpMethod.Method, record.RequestUri, record.Timestamp))
        : null;
}
