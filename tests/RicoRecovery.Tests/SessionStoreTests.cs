using RicoRecovery.Core.Models;
using RicoRecovery.Infrastructure;
using RicoRecovery.Recovery.Carving;
using RicoRecovery.Recovery.Sessions;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class SessionStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-store-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void SavedSessionIsLoadedUnchanged()
    {
        var store = new SessionStore(root);
        var session = store.Save(Start() with
        {
            FilesFound = 5,
            Warnings = ["Hinweis"],
            Volumes = [new SessionVolume(0, 0, 1000, FileSystemType.Fat16, "X", 512, null)]
        });

        var loaded = store.Load(session.Id);

        Assert.NotNull(loaded);
        Assert.Equal(session.Id, loaded.Id);
        Assert.Equal(5, loaded.FilesFound);
        Assert.Equal("Hinweis", Assert.Single(loaded.Warnings));
        Assert.Equal(FileSystemType.Fat16, Assert.Single(loaded.Volumes).Type);
        Assert.Equal(ScanMethod.QuickScan, loaded.Method);
    }

    [Fact]
    public void UnknownSessionIsNull()
    {
        Assert.Null(new SessionStore(root).Load(Guid.NewGuid()));
    }

    [Fact]
    public void ListIsSortedNewestFirstAndSkipsCorruptSessions()
    {
        var store = new SessionStore(root);
        var older = store.Save(Start() with { Created = DateTimeOffset.Now.AddHours(-2) });
        var newer = store.Save(Start());
        var broken = Guid.NewGuid();
        Directory.CreateDirectory(store.SessionDirectory(broken));
        File.WriteAllText(store.SessionFile(broken), "{ kaputt");

        var list = store.List();

        Assert.Equal(2, list.Count);
        Assert.Equal(newer.Id, list[0].Id);
        Assert.Equal(older.Id, list[1].Id);
    }

    [Fact]
    public void DeleteRemovesTheWholeSessionFolder()
    {
        var store = new SessionStore(root);
        var session = store.Save(Start());

        store.Delete(session.Id);

        Assert.False(Directory.Exists(store.SessionDirectory(session.Id)));
        Assert.Empty(store.List());
    }

    [Fact]
    public void RunningSessionsAreMarkedAsInterrupted()
    {
        var store = new SessionStore(root);
        var running = store.Save(Start());
        var completed = store.Save(Start() with { Status = SessionStatus.Completed });

        var changed = store.MarkInterrupted();

        Assert.Equal(running.Id, Assert.Single(changed).Id);
        Assert.Equal(SessionStatus.Cancelled, store.Load(running.Id)!.Status);
        Assert.Contains("Unterbrochen", store.Load(running.Id)!.Summary);
        Assert.Equal(SessionStatus.Completed, store.Load(completed.Id)!.Status);
    }

    [Fact]
    public void PurgeKeepsRunningSessions()
    {
        var store = new SessionStore(root);
        var running = store.Save(Start());
        store.Save(Start() with { Status = SessionStatus.Completed });
        store.Save(Start() with { Status = SessionStatus.Cancelled });

        var removed = store.PurgeOlderThan(DateTimeOffset.Now.AddDays(1));

        Assert.Equal(2, removed);
        Assert.Equal(running.Id, Assert.Single(store.List()).Id);
    }

    [Fact]
    public async Task ItemsAreRoundTrippedAndTruncatedLastLinesAreIgnored()
    {
        var store = new SessionStore(root);
        var session = store.Save(Start());
        var first = Item("/a.txt", [new DataRun(512, 100, false)], null);
        var second = Item("/b.txt", [], new byte[] { 1, 2, 3 });

        await store.AppendItemsAsync(session.Id, [new ScanItem(0, first), new ScanItem(1, second)]);
        await File.AppendAllTextAsync(store.ItemsPath(session.Id), "{\"VolumeIndex\":0,\"Entry\":{\"Name\":");

        var items = new List<ScanItem>();

        await foreach (var item in store.ReadItemsAsync(session.Id))
        {
            items.Add(item);
        }

        Assert.Equal(2, items.Count);
        Assert.Equal("/a.txt", items[0].Entry.Path);
        Assert.Equal(512, Assert.Single(items[0].Entry.DataRuns).Offset);
        Assert.Equal(DataAvailability.Unallocated, items[0].Entry.Availability);
        Assert.Equal(new byte[] { 1, 2, 3 }, items[1].Entry.ResidentData);
        Assert.Equal(1, items[1].VolumeIndex);
    }

    [Fact]
    public async Task CarvedFilesAreStoredOnceAndConvertBackToCarvedFiles()
    {
        var store = new SessionStore(root);
        var session = store.Save(Start());
        var png = SignatureCatalog.All.Single(signature => signature.Name == "PNG");
        var carved = new CarvedFile(4096, 400, png, "png", IntegrityStatus.Valid, "x");

        store.AppendCarved(session.Id, StoredCarvedFile.From(carved));
        store.AppendCarved(session.Id, StoredCarvedFile.From(carved));
        store.AppendCarved(session.Id, StoredCarvedFile.From(carved with { Offset = 8192 }));

        var stored = new List<StoredCarvedFile>();

        await foreach (var file in store.ReadCarvedAsync(session.Id))
        {
            stored.Add(file);
        }

        Assert.Equal(2, stored.Count);
        Assert.Equal(2, await store.CountCarvedAsync(session.Id));

        var restored = stored[0].ToCarvedFile(SignatureCatalog.All);

        Assert.NotNull(restored);
        Assert.Equal(png.Name, restored.Signature.Name);
        Assert.Equal(IntegrityStatus.Valid, restored.Integrity);
        Assert.Null((stored[0] with { SignatureName = "gibt es nicht" }).ToCarvedFile(SignatureCatalog.All));
    }

    [Fact]
    public void ExclusionsAreRoundTripped()
    {
        var store = new SessionStore(root);
        var session = store.Save(Start());

        store.SaveExclusions(session.Id, [new DataRun(512, 1024, false), new DataRun(0, 4096, true)]);

        var loaded = store.LoadExclusions(session.Id);

        Assert.Equal(2, loaded.Count);
        Assert.Equal(1024, loaded[0].Length);
        Assert.True(loaded[1].IsSparse);
        Assert.Empty(store.LoadExclusions(Guid.NewGuid()));
    }

    [Fact]
    public async Task LogEntriesAreReadAndFilteredByLevel()
    {
        var store = new SessionStore(root);
        var session = store.Save(Start());

        using (var logger = new JsonLinesScanLogger(store.LogPath(session.Id)))
        {
            await logger.WriteAsync(new ScanLogEntry(DateTimeOffset.Now, LogLevels.Info, "a"));
            await logger.WriteAsync(new ScanLogEntry(DateTimeOffset.Now, LogLevels.Warning, "b"));
            await logger.WriteAsync(new ScanLogEntry(DateTimeOffset.Now, LogLevels.Error, "c"));
        }

        Assert.Equal(3, (await store.ReadLogAsync(session.Id)).Count);
        Assert.Equal(["b", "c"], (await store.ReadLogAsync(session.Id, LogLevels.Warning)).Select(entry => entry.Message).ToArray());
        Assert.Equal("c", Assert.Single(await store.ReadLogAsync(session.Id, LogLevels.Error)).Message);
    }

    [Fact]
    public void CanResumeOnlyForInterruptedDeepScansWithRemainingRange()
    {
        var deep = ScanSession.Start(ScanMethod.DeepScan, "x", "k", 1000, 512) with { RangeEnd = 1000, Checkpoint = 400, Status = SessionStatus.Cancelled };

        Assert.True(deep.CanResume);
        Assert.False((deep with { Status = SessionStatus.Completed }).CanResume);
        Assert.False((deep with { Checkpoint = 1000 }).CanResume);
        Assert.False((deep with { Method = ScanMethod.QuickScan }).CanResume);
        Assert.True((deep with { Status = SessionStatus.Failed }).CanResume);
    }

    [Fact]
    public void BlankRootIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new SessionStore(" "));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }

    private static ScanSession Start() => ScanSession.Start(ScanMethod.QuickScan, "Datenträger", "disk:2", 1000, 512);

    private static FileSystemEntry Item(string path, IReadOnlyList<DataRun> runs, byte[]? resident) =>
        new(Path.GetFileName(path), path, 100, false, true, DateTimeOffset.Now, FileSystemType.Fat16, DataAvailability.Unallocated, runs, resident, null);
}
