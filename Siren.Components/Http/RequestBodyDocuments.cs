using Microsoft.Extensions.Logging;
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
    private readonly ILogger<RequestBodyDocuments> _logger;
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, OpenBody> _open = [];
    private readonly List<Task> _running = [];

    public RequestBodyDocuments(RequestTabsState tabs, ILogger<RequestBodyDocuments> logger)
    {
        _tabs = tabs;
        _logger = logger;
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

                Run(open.Document.CloseAsync());
            }

            open = _open[tab.Id] = new OpenBody(tab.Id, request);
            Run(FollowAsync(open));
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

    // Kept so that disposing can wait for it
    private void Run(Task task)
    {
        _running.RemoveAll(t => t.IsCompleted);
        _running.Add(LogFailureAsync(task));
    }

    private async Task LogFailureAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to follow or close a request body");
        }
    }

    private async Task FollowAsync(OpenBody open)
    {
        using var connection = open.Document.Connect($"request-body:{open.TabId:N}");
        await foreach (var signal in connection.Signals.ReadAllAsync())
        {
            if (signal.Kind != DocumentSignalKind.Updated)
                continue;

            connection.Acknowledge(signal.Version);

            try
            {
                Store(open);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to store a request body");
            }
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
                Run(open.Document.CloseAsync());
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
        _tabs.TabsChanged -= CloseOldDocuments;

        Task[] running;
        lock (_gate)
        {
            foreach (var open in _open.Values)
                Run(open.Document.CloseAsync());

            _open.Clear();
            running = [.. _running];
        }

        await Task.WhenAll(running);
    }

    private sealed class OpenBody(Guid tabId, HttpRequest request)
    {
        public Guid TabId { get; } = tabId;

        public HttpRequest Request { get; } = request;

        public EditorDocument Document { get; } = new(request.RawBody ?? "");

        public int StoredVersion { get; set; }
    }
}
