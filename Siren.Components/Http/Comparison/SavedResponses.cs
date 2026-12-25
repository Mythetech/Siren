using Siren.Components.History;
using Siren.Components.Http.Models;

namespace Siren.Components.Http.Comparison;

public interface ISavedResponses
{
    /// <summary>
    /// Lists the saved responses to the request the tab's response answered, newest first. The tab's own response
    /// and the one before it are left out.
    /// </summary>
    Task<IReadOnlyList<ReceivedResponse>> ForAsync(SirenNetworkRequest tab);
}

public sealed class SavedResponses(IHistoryService history) : ISavedResponses
{
    private const int MaxCount = 20;

    public Task<IReadOnlyList<ReceivedResponse>> ForAsync(SirenNetworkRequest tab)
    {
        var method = tab.Origin?.Method ?? tab.Request?.Method?.Method;
        var address = Address(tab.Origin?.RequestUri ?? tab.Request?.RequestUri);
        if (method is null || address.Length == 0)
            return Task.FromResult<IReadOnlyList<ReceivedResponse>>([]);

        ReceivedResponse?[] shown = [tab.Response is null ? null : new(tab.Response, tab.Origin), tab.Previous];

        // The first read loads the whole history from disk
        return Task.Run<IReadOnlyList<ReceivedResponse>>(() => history.GetHistory()
            .Where(record => record.HttpMethod.Method == method && Address(record.RequestUri) == address)
            .OrderByDescending(record => record.Timestamp)
            .Select(ReceivedResponse.From)
            .OfType<ReceivedResponse>()
            .Where(saved => !shown.Any(response => IsSame(response, saved)))
            .Take(MaxCount)
            .ToList());
    }

    // A response just received is the saved one itself, and one loaded from history is a copy with the same origin
    private static bool IsSame(ReceivedResponse? response, ReceivedResponse saved)
        => response is not null && (ReferenceEquals(response.Result, saved.Result) || response.Origin == saved.Origin);

    private static string Address(string? requestUri) => (requestUri ?? "").Trim().Split('?', '#')[0];
}
