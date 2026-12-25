using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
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
    private readonly ILogger<SirenDatabase> _logger;
    private readonly TimeSpan _patience;
    private readonly Lock _gate = new();

    public SirenDatabase(string path, ILogger<SirenDatabase> logger, TimeSpan? patience = null)
    {
        FilePath = Path.GetFullPath(path);
        _logger = logger;
        _patience = patience ?? TimeSpan.FromSeconds(10);
        LockName = "Siren-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(FilePath.ToLowerInvariant())));
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "siren.db");

    public string FilePath { get; }

    /// <summary>
    /// Names the lock every process with this file takes, built from the full path so other files have their own.
    /// </summary>
    public string LockName { get; }

    /// <summary>
    /// Raised when an operation was given up, and so not saved, because the file stayed in use.
    /// </summary>
    public event Action? GaveUp;

    public string DamagedCopyPath => Beside("-damaged");

    private string LogFilePath => Beside("-log");

    /// <summary>
    /// Runs work on the open database. The work must be synchronous, not call back into this class, and read what it
    /// returns to the end. Throws <see cref="TimeoutException"/> when the file stays in use.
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
        if (_gate.IsHeldByCurrentThread)
            throw new InvalidOperationException("Work on the database can't start more work on it");

        if (TryInTurn(work, out var result))
            return result;

        _logger.LogError("Gave up on a database operation because the file stayed in use for {Patience}", _patience);
        GaveUp?.Invoke();
        throw new TimeoutException("The database stayed in use");
    }

    private bool TryInTurn<T>(Func<T> work, [MaybeNullWhen(false)] out T result)
    {
        result = default;
        var started = Stopwatch.GetTimestamp();

        if (!_gate.TryEnter(_patience))
            return false;

        try
        {
            using var mutex = OpenMutex();
            if (mutex is null)
            {
                result = work();
                return true;
            }

            var left = _patience - Stopwatch.GetElapsedTime(started);
            if (!TryTake(mutex, left > TimeSpan.Zero ? left : TimeSpan.Zero))
                return false;

            try
            {
                result = work();
                return true;
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
        finally
        {
            _gate.Exit();
        }
    }

    private static bool TryTake(Mutex mutex, TimeSpan patience)
    {
        try
        {
            return mutex.WaitOne(patience);
        }
        catch (AbandonedMutexException)
        {
            // A copy that crashed held it. It is ours now, and LiteDB recovers the log when it opens the file.
            return true;
        }
    }

    private Mutex? OpenMutex()
    {
        try
        {
            return new Mutex(LockName, new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException or PlatformNotSupportedException)
        {
            _logger.LogWarning(ex, "Could not lock the database against other copies of Siren");
            return null;
        }
    }
}
