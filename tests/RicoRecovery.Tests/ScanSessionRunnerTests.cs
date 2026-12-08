using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Models;
using RicoRecovery.FileSystems;
using RicoRecovery.Recovery.Carving;
using RicoRecovery.Recovery.Sessions;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class ScanSessionRunnerTests : IDisposable
{
    private const int MiB = 1024 * 1024;

    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-runner-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task QuickScanIsPersistedWithItemsVolumesAndLog()
    {
        var store = new SessionStore(root);
        var builder = new Fat16ImageBuilder();
        builder.SetFat(2, 0xFFFF);
        builder.AddEntry(0, "KEEP.BIN", 0x20, 2, 10, false);
        builder.AddEntry(0, "GONE.BIN", 0x20, 5, 10, true);
        var progress = new CollectingProgress();

        var session = await Runner(store).RunQuickScanAsync(new MemoryBlockSource(builder.Image), "disk:1", progress);

        Assert.Equal(SessionStatus.Completed, session.Status);
        Assert.Equal(1.0, session.Progress);
        Assert.Equal(2, session.FilesFound);
        Assert.Equal(1, session.DeletedFound);
        Assert.Equal("Mbr", session.PartitionScheme);
        Assert.Equal(FileSystemType.Fat16, Assert.Single(session.Volumes).Type);
        Assert.Equal("TESTVOL", session.Volumes[0].Label);
        Assert.Equal(1.0, progress.Reports[^1].Fraction);

        var loaded = store.Load(session.Id);

        Assert.NotNull(loaded);
        Assert.Equal(SessionStatus.Completed, loaded.Status);

        var paths = new List<string>();

        await foreach (var item in store.ReadItemsAsync(session.Id))
        {
            paths.Add(item.Entry.Path);
        }

        Assert.Equal(["/GONE.BIN", "/KEEP.BIN"], paths.Order().ToArray());

        var log = await store.ReadLogAsync(session.Id);

        Assert.Contains(log, entry => entry.Message.StartsWith("Schnellscan gestartet", StringComparison.Ordinal));
        Assert.Contains(log, entry => entry.Message.StartsWith("Schnellscan beendet", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CancelledQuickScanIsStoredAsCancelledWithoutThrowing()
    {
        var store = new SessionStore(root);
        var builder = new Fat16ImageBuilder();
        builder.SetFat(2, 0xFFFF);
        builder.AddEntry(0, "KEEP.BIN", 0x20, 2, 10, false);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var session = await Runner(store).RunQuickScanAsync(new MemoryBlockSource(builder.Image), "disk:1", null, cancellation.Token);

        Assert.Equal(SessionStatus.Cancelled, session.Status);
        Assert.False(session.CanResume);
        Assert.Equal(SessionStatus.Cancelled, store.Load(session.Id)!.Status);
        Assert.Contains(await store.ReadLogAsync(session.Id), entry => entry.Message.Contains("abgebrochen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnexpectedErrorsAreStoredAsFailedSession()
    {
        var store = new SessionStore(root);

        var session = await Runner(store).RunQuickScanAsync(new ThrowingSource(), "disk:9");

        Assert.Equal(SessionStatus.Failed, session.Status);
        Assert.Equal(1, session.ErrorCount);
        Assert.Contains("Gerätefehler", session.Summary);
        Assert.Contains(await store.ReadLogAsync(session.Id, LogLevels.Error), entry => entry.Message.Contains("Gerätefehler", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DeepScanStoresCarvedFilesAndFinishesAtTheRangeEnd()
    {
        var store = new SessionStore(root);
        var image = new byte[64 * 512];
        SampleFiles.Png().CopyTo(image, 4 * 512);
        SampleFiles.Gif().CopyTo(image, 10 * 512);

        var session = await Runner(store).RunDeepScanAsync(new MemoryBlockSource(image), "img:1");

        Assert.Equal(SessionStatus.Completed, session.Status);
        Assert.Equal(2, session.FilesFound);
        Assert.Equal(session.RangeEnd, session.Checkpoint);
        Assert.False(session.CanResume);

        var extensions = new List<string>();

        await foreach (var stored in store.ReadCarvedAsync(session.Id))
        {
            Assert.NotNull(stored.ToCarvedFile(SignatureCatalog.All));
            extensions.Add(stored.Extension);
        }

        Assert.Equal(["gif", "png"], extensions.Order().ToArray());
    }

    [Fact]
    public async Task InterruptedDeepScanResumesAtItsCheckpoint()
    {
        var store = new SessionStore(root);
        var image = new byte[24 * MiB];
        SampleFiles.Png().CopyTo(image, 1 * MiB);
        SampleFiles.Gif().CopyTo(image, 10 * MiB);
        SampleFiles.Jpeg().CopyTo(image, 20 * MiB);
        var source = new MemoryBlockSource(image);
        var runner = Runner(store);
        using var cancellation = new CancellationTokenSource();

        var interrupted = await runner.RunDeepScanAsync(source, "img:2", null, new CancelOnFirstReport(cancellation), cancellation.Token);

        Assert.Equal(SessionStatus.Cancelled, interrupted.Status);
        Assert.True(interrupted.CanResume);
        Assert.Equal(8L * MiB, interrupted.Checkpoint!.Value);
        Assert.Equal(1, await store.CountCarvedAsync(interrupted.Id));

        var resumed = await runner.ResumeAsync(interrupted.Id, source, "img:2");

        Assert.Equal(SessionStatus.Completed, resumed.Status);
        Assert.Equal(3, resumed.FilesFound);
        Assert.Equal(3, await store.CountCarvedAsync(resumed.Id));
        Assert.Equal(interrupted.Id, resumed.Id);
    }

    [Fact]
    public async Task ResumeRejectsCompletedSessionsAndMismatchingSources()
    {
        var store = new SessionStore(root);
        var image = new byte[64 * 512];
        SampleFiles.Png().CopyTo(image, 4 * 512);
        var runner = Runner(store);

        var completed = await runner.RunDeepScanAsync(new MemoryBlockSource(image), "img:3");

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ResumeAsync(completed.Id, new MemoryBlockSource(image), "img:3"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ResumeAsync(Guid.NewGuid(), new MemoryBlockSource(image), "img:3"));

        var big = new byte[24 * MiB];
        using var cancellation = new CancellationTokenSource();
        var interrupted = await runner.RunDeepScanAsync(new MemoryBlockSource(big), "img:4", null, new CancelOnFirstReport(cancellation), cancellation.Token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ResumeAsync(interrupted.Id, new MemoryBlockSource(new byte[16 * MiB]), "img:4"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ResumeAsync(interrupted.Id, new MemoryBlockSource(big), "anderer-schluessel"));
    }

    [Fact]
    public async Task PartitionAnalysisStoresTheFoundFileSystems()
    {
        var store = new SessionStore(root);
        var image = new Fat16ImageBuilder().Image;
        var disk = new byte[image.Length + 1 * MiB];
        image.CopyTo(disk, 1 * MiB);

        var session = await Runner(store).RunPartitionAnalysisAsync(new MemoryBlockSource(disk), "disk:5");

        Assert.Equal(SessionStatus.Completed, session.Status);

        var volume = Assert.Single(session.Volumes);
        Assert.Equal(1L * MiB, volume.Offset);
        Assert.Equal(FileSystemType.Fat16, volume.Type);
        Assert.Contains("nicht in der Partitionstabelle", session.Summary);
    }

    [Fact]
    public async Task RecoveryResultsAreRecordedInTheSession()
    {
        var store = new SessionStore(root);
        var builder = new Fat16ImageBuilder();
        var runner = Runner(store);
        var session = await runner.RunQuickScanAsync(new MemoryBlockSource(builder.Image), "disk:1");
        var report = new RecoveryReport(
            [
                new RecoveryFileResult("/a", @"D:\a", RecoveryOutcome.Recovered, 10, 0, null, "ok"),
                new RecoveryFileResult("/b", null, RecoveryOutcome.Failed, 0, 0, null, "Fehler")
            ],
            10,
            1,
            1,
            0);

        var updated = await runner.RecordRecoveryAsync(session.Id, report);

        Assert.Equal(1, updated.RecoveredFiles);
        Assert.Equal(1, updated.ErrorCount);

        var results = new List<RecoveryFileResult>();

        await foreach (var result in store.ReadRecoveryAsync(session.Id))
        {
            results.Add(result);
        }

        Assert.Equal(2, results.Count);
        Assert.Equal(RecoveryOutcome.Failed, results[1].Outcome);
        Assert.Contains(await store.ReadLogAsync(session.Id, LogLevels.Warning), entry => entry.Message.StartsWith("Wiederherstellung:", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }

    private static ScanSessionRunner Runner(SessionStore store) => new(store, DefaultFileSystems.CreateRegistry());

    private sealed class CancelOnFirstReport(CancellationTokenSource cancellation) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value) => cancellation.Cancel();
    }

    private sealed class CollectingProgress : IProgress<ScanProgress>
    {
        public List<ScanProgress> Reports { get; } = [];

        public void Report(ScanProgress value) => Reports.Add(value);
    }

    private sealed class ThrowingSource : IBlockSource
    {
        public string DisplayName => "Defekter Datenträger";

        public long Length => 1024 * 1024;

        public int SectorSize => 512;

        public ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Gerätefehler");

        public void Dispose()
        {
        }
    }
}
