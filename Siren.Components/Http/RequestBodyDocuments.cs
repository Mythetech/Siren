using Mythetech.Editor.Core;
using Siren.Components.Editing;
using Siren.Components.Http.Models;

namespace Siren.Components.Http;

/// <summary>
/// Holds the document the body editor edits for each request tab, and stores what is typed in it on that tab. A tab
/// keeps its document, and with it the undo history, until it is closed or its request is replaced.
/// </summary>
public sealed class RequestBodyDocuments : IAsyncDisposable, IDisposable
{
    private readonly RequestTabsState _tabs;
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, OpenBody> _open = [];
    private readonly List<Task> _following = [];

    public RequestBodyDocuments(RequestTabsState tabs)
    {
        _tabs = tabs;
        _tabs.TabsChanged += CloseOldDocuments;
    }

    /// <summary>
    /// The document for the tab's body.
    /// </summary>
    public EditorDocument For(SirenNetworkRequest tab)
    {
        lock (_gate)
        {
            var request = tab.Request ??= new HttpRequest();
            if (_open.TryGetValue(tab.Id, out var open))
            {
                if (ReferenceEquals(open.Request, request))
                    return open.Document;

                open.Document.Dispose();
            }

            open = _open[tab.Id] = new OpenBody(tab.Id, request);
            _following.RemoveAll(task => task.IsCompleted);
            _following.Add(FollowAsync(open));
            return open.Document;
        }
    }

    /// <summary>
    /// Stores what the tab's document holds now, for a caller about to read the request.
    /// </summary>
    public void Commit(Guid tabId)
    {
        OpenBody? open;
        lock (_gate)
            _open.TryGetValue(tabId, out open);

        if (open is not null)
            Store(open);
    }

    private async Task FollowAsync(OpenBody open)
    {
        using var connection = open.Document.Connect($"request-body:{open.TabId:N}");
        await foreach (var signal in connection.Signals.ReadAllAsync())
        {
            if (signal.Kind != DocumentSignalKind.Updated)
                continue;

            connection.Acknowledge(signal.Version);
            Store(open);
        }
    }

    // Under a lock, so that a text read earlier is never stored over a later one
    private void Store(OpenBody open)
    {
        lock (open)
        {
            var snapshot = open.Document.Snapshot();
            if (snapshot.Version == open.StoredVersion)
                return;

            open.StoredVersion = snapshot.Version;
            _tabs.SetRawBody(open.TabId, open.Request, snapshot.WithLineEndings(open.Document));
        }
    }

    private void CloseOldDocuments()
    {
        var tabs = _tabs.Tabs.Select(tab => tab.Id).ToHashSet();

        lock (_gate)
        {
            foreach (var open in _open.Values.Where(open => !tabs.Contains(open.TabId)).ToList())
            {
                _open.Remove(open.TabId);
                open.Document.Dispose();
            }
        }
    }

    public void Dispose()
    {
        _tabs.TabsChanged -= CloseOldDocuments;

        lock (_gate)
        {
            foreach (var open in _open.Values)
                open.Document.Dispose();

            _open.Clear();
        }
    }

    public async ValueTask DisposeAsync()
    {
        Dispose();

        Task[] following;
        lock (_gate)
            following = [.. _following];

        await Task.WhenAll(following);
    }

    private sealed class OpenBody(Guid tabId, HttpRequest request)
    {
        public Guid TabId { get; } = tabId;

        public HttpRequest Request { get; } = request;

        public EditorDocument Document { get; } = new(request.RawBody ?? "");

        public int StoredVersion { get; set; }
    }
}
