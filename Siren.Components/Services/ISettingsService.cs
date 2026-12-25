namespace Siren.Components.Services;

/// <summary>
/// Service for managing application data (purge, size queries).
/// Settings are now managed by Mythetech.Framework.
/// </summary>
public interface IAppDataService
{
    void PurgeSavedData();
    long GetAppDataSize();

    /// <summary>
    /// Raised when saved data could not be read or written because another copy of Siren kept it in use
    /// </summary>
    event Action? DataInUse;
}

