using Mythetech.Framework.Infrastructure.Smoke;
using Siren.Infrastructure;

namespace Siren.Smoke;

/// <summary>
/// Passes when the Siren database, which holds history, collections, variables and mock routes, exists after
/// startup, opens, and lists its collections. Startup only reads it for the environment list, so this covers
/// the store the history, collections and mock server panels depend on even when they have not rendered.
/// Only reads, so a local smoke run leaves the developer's data untouched.
/// </summary>
public sealed class DatabaseSmokeCheck(SirenDatabase database) : ISmokeCheck
{
    public string Name => "siren/database";

    public Task RunAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(database.FilePath))
            throw new FileNotFoundException("The Siren database was not created at startup", database.FilePath);

        _ = database.Run(db => db.GetCollectionNames().ToList());

        return Task.CompletedTask;
    }
}
