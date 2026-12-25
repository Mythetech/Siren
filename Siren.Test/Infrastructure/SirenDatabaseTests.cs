using LiteDB;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Siren.Collections;
using Siren.Components;
using Siren.Components.History;
using Siren.Components.Http.Models;
using Siren.Components.Services;
using Siren.Components.Variables;
using Siren.History;
using Siren.Infrastructure;
using Siren.MockServer;
using Siren.Variables;

namespace Siren.Test.Infrastructure;

public sealed class SirenDatabaseTests : IDisposable
{
    private const int Writes = 40;

    private readonly string _folder = Directory.CreateTempSubdirectory("siren-database-").FullName;

    private string DatabasePath => Path.Combine(_folder, "siren.db");

    private string LogPath => Path.Combine(_folder, "siren-log.db");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private SirenDatabase Open() => new(DatabasePath, NullLogger<SirenDatabase>.Instance);

    private static CollectionsService Collections(SirenDatabase database) =>
        new(NullLogger<CollectionsService>.Instance, Substitute.For<IHttpClientFactory>(), database);

    private static HistoryService History(SirenDatabase database) => new(NullLogger<HistoryService>.Instance, database);

    private static MockServerService MockServers(SirenDatabase database) =>
        new(NullLogger<MockServerService>.Instance, new MockBodyRenderer(Substitute.For<IVariableSubstitutionService>(), new SirenAppState(), NullLogger<MockBodyRenderer>.Instance), database);

    private static Task WriteAsync(Action<int> write) => Task.Factory.StartNew(() =>
    {
        for (var i = 0; i < Writes; i++)
            write(i);
    }, TaskCreationOptions.LongRunning);

    [Fact(DisplayName = "Collections, history, variables and mock servers written at once are all there after a restart")]
    public async Task WritesAtOnce_AreAllKept()
    {
        var database = Open();
        var collections = Collections(database);
        var history = History(database);
        var variables = new VariablesService(database);
        using var mockServers = MockServers(database);
        var collection = collections.CreateCollection("Shared", []);

        await Task.WhenAll(
            WriteAsync(i => collections.AddRequestToCollection(collection.Id, new HttpRequest { RequestUri = $"https://example.com/{i}" })),
            WriteAsync(i => history.AddHistoryRecord(new HistoryRecord { RequestUri = $"https://example.com/{i}" })),
            WriteAsync(i => variables.CreateVariable(Variable.Create($"key{i}", $"value{i}"))),
            WriteAsync(i => mockServers.CreateConfiguration($"Mock {i}")));

        var reopened = Open();
        Collections(reopened).GetCollections().ShouldHaveSingleItem().Requests!.Count.ShouldBe(Writes);
        History(reopened).GetHistory().Count.ShouldBe(Writes);
        new VariablesService(reopened).GetVariables().Count.ShouldBe(Writes);
        using var reopenedMockServers = MockServers(reopened);
        reopenedMockServers.GetConfigurations().Count.ShouldBe(Writes);
    }

    [Fact(DisplayName = "Two copies of Siren writing at once both keep what they saved")]
    public async Task TwoCopies_BothKeepTheirWrites()
    {
        var history = History(Open());
        var variables = new VariablesService(Open());

        await Task.WhenAll(
            WriteAsync(i => history.AddHistoryRecord(new HistoryRecord { RequestUri = $"https://example.com/{i}" })),
            WriteAsync(i => variables.CreateVariable(Variable.Create($"key{i}", $"value{i}"))));

        var reopened = Open();
        History(reopened).GetHistory().Count.ShouldBe(Writes);
        new VariablesService(reopened).GetVariables().Count.ShouldBe(Writes);
    }

    [Fact(DisplayName = "Requests added to one collection from two places at once are all kept")]
    public async Task AddsToOneCollection_AreAllKept()
    {
        var collections = Collections(Open());
        var collection = collections.CreateCollection("Shared", []);

        await Task.WhenAll(
            WriteAsync(i => collections.AddRequestToCollection(collection.Id, new HttpRequest { RequestUri = $"https://example.com/panel/{i}" })),
            WriteAsync(i => collections.AddRequestToCollection(collection.Id, new HttpRequest { RequestUri = $"https://example.com/mcp/{i}" })));

        Collections(Open()).GetCollections().ShouldHaveSingleItem().Requests!.Count.ShouldBe(Writes * 2);
    }

    [Fact(DisplayName = "Writes a crash left in the log are there at the next start")]
    public void LogLeftByACrash_IsRecovered()
    {
        var crashed = Path.Combine(_folder, "crashed.db");
        using (var db = new LiteDatabase(crashed))
        {
            db.GetCollection<PersistentVariable>().Insert(PersistentVariable.Create(Variable.Create("key", "value")));
            File.Copy(crashed, DatabasePath);
            File.Copy(Path.Combine(_folder, "crashed-log.db"), LogPath);
        }

        new FileInfo(LogPath).Length.ShouldBeGreaterThan(0);

        new VariablesService(Open()).GetVariables().ShouldHaveSingleItem().Key.ShouldBe("key");
    }

    [Fact(DisplayName = "Deleting the app data removes the log with it, and saving works afterwards")]
    public void Purge_RemovesTheLogToo()
    {
        var database = Open();
        var variables = new VariablesService(database);
        variables.CreateVariable(Variable.Create("old", "value"));
        File.Copy(DatabasePath, LogPath);

        new AppDataService(database).PurgeSavedData();

        File.Exists(DatabasePath).ShouldBeFalse();
        File.Exists(LogPath).ShouldBeFalse();
        variables.CreateVariable(Variable.Create("new", "value"));
        variables.GetVariables().ShouldHaveSingleItem().Key.ShouldBe("new");
    }

    [Fact(DisplayName = "History that can't be read is reported, and the damaged file is copied once")]
    public void UnreadableHistory_IsReportedAndCopied()
    {
        var database = Open();
        SaveUnreadableHistory(database);
        var damaged = File.ReadAllBytes(DatabasePath);
        var history = History(database);

        history.GetHistory().ShouldBeEmpty();

        history.ReadProblem.ShouldNotBeNull().ShouldContain(database.DamagedCopyPath);
        File.ReadAllBytes(database.DamagedCopyPath).ShouldBe(damaged);

        new VariablesService(database).CreateVariable(Variable.Create("key", "value"));
        History(database).GetHistory();
        File.ReadAllBytes(database.DamagedCopyPath).ShouldBe(damaged);
    }

    [Fact(DisplayName = "History that can be read reports nothing and copies nothing")]
    public void ReadableHistory_ReportsNothing()
    {
        var database = Open();
        var history = History(database);
        history.AddHistoryRecord(new HistoryRecord { RequestUri = "https://example.com" });

        History(database).GetHistory().ShouldHaveSingleItem();

        history.ReadProblem.ShouldBeNull();
        File.Exists(database.DamagedCopyPath).ShouldBeFalse();
    }

    [Fact(DisplayName = "Deleting the app data deletes the copy of a damaged file too")]
    public void Purge_RemovesTheDamagedCopy()
    {
        var database = Open();
        SaveUnreadableHistory(database);
        History(database).GetHistory();

        new AppDataService(database).PurgeSavedData();

        Directory.GetFiles(_folder).ShouldBeEmpty();
    }

    // A status that is not a number fails to load, as a record on a damaged page does
    private static void SaveUnreadableHistory(SirenDatabase database) => database.Run(db =>
        db.GetCollection(nameof(PersistentHistoryRecord)).Insert(new BsonDocument { ["_id"] = Guid.NewGuid(), ["StatusCode"] = new BsonDocument() }));

    [Fact(DisplayName = "The next to wait takes over a lock whose owner died, recovers the log and releases the lock")]
    public async Task AbandonedLock_IsTakenOver()
    {
        var database = Open();
        var crashed = Path.Combine(_folder, "crashed.db");
        using (var db = new LiteDatabase(crashed))
        {
            db.GetCollection<PersistentVariable>().Insert(PersistentVariable.Create(Variable.Create("key", "value")));
            File.Copy(crashed, DatabasePath);
            File.Copy(Path.Combine(_folder, "crashed-log.db"), LogPath);
        }

        using var mutex = OtherProcessLock(database);
        await OnItsOwnThread(() => mutex.WaitOne());

        new VariablesService(database).GetVariables().ShouldHaveSingleItem().Key.ShouldBe("key");

        (await OnItsOwnThread(() => TakeAndRelease(mutex))).ShouldBeTrue();
    }

    [Fact(DisplayName = "An operation gives up, says so and releases nothing it doesn't own when another process hangs")]
    public async Task HungProcess_IsNotWaitedForForever()
    {
        var database = new SirenDatabase(DatabasePath, NullLogger<SirenDatabase>.Instance, TimeSpan.FromMilliseconds(200));
        var reports = 0;
        new AppDataService(database).DataInUse += () => reports++;
        using var hung = new HeldLock(database);
        await hung.Taken;

        Should.Throw<TimeoutException>(() => new VariablesService(database).CreateVariable(Variable.Create("key", "value")));
        reports.ShouldBe(1);

        hung.Dispose();
        new VariablesService(database).GetVariables().ShouldBeEmpty();
    }

    [Fact(DisplayName = "An operation gives up when another one in the same app hangs")]
    public async Task HungOperation_IsNotWaitedForForever()
    {
        var database = new SirenDatabase(DatabasePath, NullLogger<SirenDatabase>.Instance, TimeSpan.FromMilliseconds(200));
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hung = OnItsOwnThread(() => database.Run(_ =>
        {
            started.SetResult();
            return release.Wait(TimeSpan.FromSeconds(30));
        }));
        await started.Task;

        var second = OnItsOwnThread(() => database.Run(db => db.GetCollectionNames().Count()));
        var gaveUp = await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(10))) == second;
        release.Set();
        await hung;

        gaveUp.ShouldBeTrue();
        await second.ShouldThrowAsync<TimeoutException>();
    }

    [Fact(DisplayName = "Work that calls back into the database is refused, and the database works afterwards")]
    public void NestedWork_IsRefused()
    {
        var database = Open();

        Should.Throw<InvalidOperationException>(() => database.Run(_ => database.Run(db => db.GetCollectionNames().Count())));

        database.Run(db => db.GetCollectionNames().Count()).ShouldBe(0);
    }

    [Fact(DisplayName = "A record that can't be saved because the data is in use doesn't fail the send, and is reported")]
    public async Task HistoryWhileInUse_IsReported()
    {
        var database = new SirenDatabase(DatabasePath, NullLogger<SirenDatabase>.Instance, TimeSpan.FromMilliseconds(200));
        var reports = 0;
        database.GaveUp += () => reports++;
        using var hung = new HeldLock(database);
        await hung.Taken;

        Should.NotThrow(() => History(database).AddHistoryRecord(new HistoryRecord { RequestUri = "https://example.com" }));

        reports.ShouldBeGreaterThan(0);
        Should.Throw<TimeoutException>(() => History(database).DeleteAllHistoryRecords());
    }

    [Fact(DisplayName = "One file has one lock however its path is written, and other files have their own")]
    public void LockName_ComesFromTheFullPath()
    {
        string Name(string path) => new SirenDatabase(path, NullLogger<SirenDatabase>.Instance).LockName;

        Name(Path.Combine(_folder, "other", "..", "siren.db")).ShouldBe(Name(DatabasePath));
        Name(Path.Combine(_folder, "SIREN.db")).ShouldBe(Name(DatabasePath));
        Name(Path.Combine(_folder, "other", "siren.db")).ShouldNotBe(Name(DatabasePath));
        Name(DatabasePath).ShouldAllBe(c => char.IsAsciiLetterOrDigit(c) || c == '-');
    }

    private static Mutex OtherProcessLock(SirenDatabase database) =>
        new(database.LockName, new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });

    private static bool TakeAndRelease(Mutex mutex)
    {
        if (!mutex.WaitOne(TimeSpan.Zero))
            return false;

        mutex.ReleaseMutex();
        return true;
    }

    private static Task<T> OnItsOwnThread<T>(Func<T> work)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                result.SetResult(work());
            }
            catch (Exception ex)
            {
                result.SetException(ex);
            }
        }) { IsBackground = true };
        thread.Start();
        return result.Task;
    }

    // Holds the lock on its own thread, as another process that hangs does
    private sealed class HeldLock : IDisposable
    {
        private readonly TaskCompletionSource _taken = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _release = new();
        private readonly Thread _thread;

        public HeldLock(SirenDatabase database)
        {
            _thread = new Thread(() =>
            {
                using var mutex = OtherProcessLock(database);
                mutex.WaitOne();
                _taken.SetResult();
                _release.Wait();
                mutex.ReleaseMutex();
            }) { IsBackground = true };
            _thread.Start();
        }

        public Task Taken => _taken.Task;

        public void Dispose()
        {
            _release.Set();
            _thread.Join();
        }
    }

    [Fact(DisplayName = "A failed operation doesn't keep the database locked")]
    public async Task FailedWork_ReleasesTheDatabase()
    {
        Should.Throw<InvalidOperationException>(() => Open().Run(_ => throw new InvalidOperationException()));

        var variables = await Task.Run(() => new VariablesService(Open()).GetVariables()).WaitAsync(TimeSpan.FromSeconds(10));
        variables.ShouldBeEmpty();
    }
}
