using System.Security.Cryptography;
using System.Text;
using LiteDB;
using Microsoft.Extensions.Logging;

namespace Siren.Infrastructure;

/// <summary>
/// The siren.db file, which holds collections, history, variables and mock servers. Everything that uses the file
/// goes through here, one operation at a time, also when another copy of Siren or its --mcp mode has it in use.
/// </summary>
public sealed class SirenDatabase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly ILogger<SirenDatabase> _logger;
    private readonly string _mutexName;
    private readonly Lock _gate = new();

    public SirenDatabase(string path, ILogger<SirenDatabase> logger)
    {
        FilePath = Path.GetFullPath(path);
        _logger = logger;
        _mutexName = "Siren-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(FilePath.ToLowerInvariant())));
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "siren.db");

    public string FilePath { get; }

    public string DamagedCopyPath => Beside("-damaged");

    private string LogFilePath => Beside("-log");

    /// <summary>
    /// Runs work on the open database. The work must not call back into this class, and must read what it returns to the end.
    /// </summary>
    public T Run<T>(Func<LiteDatabase, T> work) => InTurn(() =>
    {
        // Opened for each operation, because a copy that keeps the file open misses what the others write
        using var db = new LiteDatabase(FilePath);
        return work(db);
    });

    /// <inheritdoc cref="Run{T}"/>
    public void Run(Action<LiteDatabase> work) => Run<object?>(db =>
    {
        work(db);
        return null;
    });

    public void Delete() => InTurn<object?>(() =>
    {
        File.Delete(FilePath);
        File.Delete(LogFilePath);
        File.Delete(DamagedCopyPath);
        return null;
    });

    /// <summary>
    /// Copies a file that can't be read, so later writes can't make its data harder to recover. Keeps the first copy.
    /// </summary>
    public bool TryKeepDamagedCopy()
    {
        try
        {
            return InTurn(() =>
            {
                if (!File.Exists(DamagedCopyPath))
                    File.Copy(FilePath, DamagedCopyPath);

                return true;
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
        {
            _logger.LogError(ex, "Could not copy the damaged database");
            return false;
        }
    }

    private string Beside(string suffix) => Path.ChangeExtension(FilePath, null) + suffix + Path.GetExtension(FilePath);

    private T InTurn<T>(Func<T> work)
    {
        lock (_gate)
        {
            using var mutex = OpenMutex();
            if (mutex is null)
                return work();

            Wait(mutex);
            try
            {
                return work();
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
    }

    private static void Wait(Mutex mutex)
    {
        try
        {
            if (!mutex.WaitOne(Patience))
                throw new TimeoutException("Another copy of Siren kept the database in use");
        }
        catch (AbandonedMutexException)
        {
            // A copy that crashed held it. It is ours now, and LiteDB recovers the log when it opens the file.
        }
    }

    private Mutex? OpenMutex()
    {
        try
        {
            return new Mutex(_mutexName, new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException or PlatformNotSupportedException)
        {
            _logger.LogWarning(ex, "Could not lock the database against other copies of Siren");
            return null;
        }
    }
}
