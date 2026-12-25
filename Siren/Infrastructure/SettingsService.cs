using Siren.Components.Services;

namespace Siren.Infrastructure;

/// <summary>
/// Service for managing application data (purge, size queries).
/// Settings are now managed by Mythetech.Framework settings infrastructure.
/// </summary>
public class AppDataService : IAppDataService
{
    private readonly SirenDatabase _database;

    public AppDataService(SirenDatabase database)
    {
        _database = database;
    }

    public void PurgeSavedData() => _database.Delete();

    public long GetAppDataSize()
    {
        var file = new FileInfo(_database.FilePath);
        return file.Exists ? file.Length : 0;
    }
}

