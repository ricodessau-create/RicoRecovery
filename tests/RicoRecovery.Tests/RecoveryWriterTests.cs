using System.Security.Cryptography;
using RicoRecovery.Core.Evaluation;
using RicoRecovery.Core.Models;
using RicoRecovery.Core.Safety;
using RicoRecovery.FileSystems.Fat;
using RicoRecovery.Recovery.Restore;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class RecoveryWriterTests : IDisposable
{
    private static readonly IReadOnlySet<string> NoAcknowledgements = new HashSet<string>();

    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-restore-" + Guid.NewGuid().ToString("N"));

    private string Destination => Path.Combine(root, "ziel");

    [Fact]
    public async Task ActiveFileIsRecoveredWithContentAndHash()
    {
        var (image, items, data) = await FatWithOneFile();

        var report = await Writer().RecoverAsync(new MemoryBlockSource(image), items, Options());

        var result = Assert.Single(report.Files);
        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.Equal(1, report.Recovered);
        Assert.Equal(data.Length, report.BytesWritten);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(data)), result.Sha256);
        Assert.Equal(Path.Combine(Destination, "A.BIN"), result.DestinationPath);
        Assert.Equal(data, await File.ReadAllBytesAsync(result.DestinationPath!));
        Assert.Equal(new DateTimeOffset(2024, 5, 17, 12, 30, 10, TimeSpan.Zero).UtcDateTime, File.GetLastWriteTimeUtc(result.DestinationPath!));
    }

    [Fact]
    public async Task FolderStructureIsPreserved()
    {
        var builder = new Fat16ImageBuilder();
        var data = ScanHelper.Pattern(3);
        builder.SetFat(3, 0xFFFF);
        builder.SetFat(4, 0xFFFF);
        builder.WriteData(4, data);
        builder.AddEntry(0, "DOCS", 0x10, 3, 0, false);
        builder.AddEntry(3, "A.TXT", 0x20, 4, data.Length, false);
        var items = await ItemsOf(builder.Image);

        var report = await Writer().RecoverAsync(new MemoryBlockSource(builder.Image), items, Options());

        Assert.Equal(1, report.Recovered);
        Assert.Equal(data, await File.ReadAllBytesAsync(Path.Combine(Destination, "DOCS", "A.TXT")));
    }

    [Fact]
    public async Task FlatModeIgnoresFolders()
    {
        var builder = new Fat16ImageBuilder();
        builder.SetFat(3, 0xFFFF);
        builder.SetFat(4, 0xFFFF);
        builder.WriteData(4, ScanHelper.Pattern(3));
        builder.AddEntry(0, "DOCS", 0x10, 3, 0, false);
        builder.AddEntry(3, "A.TXT", 0x20, 4, 3, false);
        var items = await ItemsOf(builder.Image);

        await Writer().RecoverAsync(new MemoryBlockSource(builder.Image), items, Options(preserve: false));

        Assert.True(File.Exists(Path.Combine(Destination, "A.TXT")));
        Assert.False(Directory.Exists(Path.Combine(Destination, "DOCS")));
    }

    [Fact]
    public async Task NameConflictsGetANumber()
    {
        var (image, items, _) = await FatWithOneFile();

        var report = await Writer().RecoverAsync(new MemoryBlockSource(image), [items[0], items[0]], Options());

        Assert.Equal(2, report.Recovered);
        Assert.True(File.Exists(Path.Combine(Destination, "A.BIN")));
        Assert.True(File.Exists(Path.Combine(Destination, "A (2).BIN")));
    }

    [Fact]
    public async Task DuplicatesAreSkippedOnRequest()
    {
        var (image, items, _) = await FatWithOneFile();

        var report = await Writer().RecoverAsync(new MemoryBlockSource(image), [items[0], items[0]], Options(skipDuplicates: true));

        Assert.Equal(1, report.Recovered);
        Assert.Equal(1, report.Skipped);
        Assert.Equal(RecoveryOutcome.SkippedDuplicate, report.Files[1].Outcome);
        Assert.Single(Directory.GetFiles(Destination, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task NotReconstructableAndDamagedFilesAreExcludedByDefault()
    {
        var (image, items, _) = await FatWithOneFile();
        var entry = items[0].Entry;
        var hopeless = new RecoveryItem(entry, new RecoverabilityAssessment(RecoverabilityStatus.NotReconstructable, []));
        var damaged = new RecoveryItem(entry, new RecoverabilityAssessment(RecoverabilityStatus.PartiallyDamaged, []));

        var report = await Writer().RecoverAsync(new MemoryBlockSource(image), [hopeless, damaged], Options());

        Assert.Equal(0, report.Recovered);
        Assert.Equal(2, report.Skipped);
        Assert.All(report.Files, file => Assert.Equal(RecoveryOutcome.SkippedExcluded, file.Outcome));
    }

    [Fact]
    public async Task DamagedFilesCanBeIncluded()
    {
        var (image, items, _) = await FatWithOneFile();
        var damaged = new RecoveryItem(items[0].Entry, new RecoverabilityAssessment(RecoverabilityStatus.PartiallyDamaged, []));

        var report = await Writer().RecoverAsync(new MemoryBlockSource(image), [damaged], Options(includeDamaged: true));

        Assert.Equal(1, report.Recovered);
    }

    [Fact]
    public async Task DestinationOnTheSourceDiskIsRefusedBeforeAnythingIsWritten()
    {
        var (image, items, _) = await FatWithOneFile();
        var writer = Writer(new FakeDiskTopology { Resolver = _ => [2] });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            writer.RecoverAsync(new MemoryBlockSource(image), items, Options(sourceDisks: [2])));

        Assert.False(Directory.Exists(Destination));
    }

    [Fact]
    public async Task InsufficientSpaceIsRefused()
    {
        var (image, items, _) = await FatWithOneFile();
        var writer = Writer(new FakeDiskTopology { Free = 1 });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            writer.RecoverAsync(new MemoryBlockSource(image), items, Options()));

        Assert.False(Directory.Exists(Destination));
    }

    [Fact]
    public async Task UnknownDestinationDiskNeedsAnAcknowledgement()
    {
        var (image, items, _) = await FatWithOneFile();
        var writer = Writer(new FakeDiskTopology { Resolver = _ => [] });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            writer.RecoverAsync(new MemoryBlockSource(image), items, Options()));

        var report = await writer.RecoverAsync(
            new MemoryBlockSource(image),
            items,
            Options() with { AcknowledgedCodes = new HashSet<string> { "DEST_UNKNOWN" } });

        Assert.Equal(1, report.Recovered);
    }

    [Fact]
    public async Task UnreadableSectorsAreReportedAsRecoveredWithErrors()
    {
        var (image, items, _) = await FatWithOneFile();
        var start = (long)Fat16ImageBuilder.ClusterOffset(2);
        var source = new FaultyBlockSource(new MemoryBlockSource(image), (start, start + 512));

        var report = await Writer().RecoverAsync(source, items, Options());

        var result = Assert.Single(report.Files);
        Assert.Equal(RecoveryOutcome.RecoveredWithErrors, result.Outcome);
        Assert.Equal(512, result.UnreadableBytes);
        Assert.Equal(1, report.Recovered);
    }

    [Fact]
    public async Task TraversalPathsStayInsideTheDestination()
    {
        var data = "hallo"u8.ToArray();
        var entry = new FileSystemEntry("evil.txt", "/../../evil.txt", 5, false, false, null, FileSystemType.Unknown, DataAvailability.Allocated, [new DataRun(0, 5, false)], null, null);
        var item = new RecoveryItem(entry, RecoverabilityEvaluator.Evaluate(entry));

        var report = await Writer().RecoverAsync(new MemoryBlockSource(data), [item], Options());

        Assert.Equal(1, report.Recovered);

        foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
        {
            Assert.StartsWith(Destination, file, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task RecoveryRefusesDirectorySymlinksThatEscapeTheDestination()
    {
        var data = "hallo"u8.ToArray();
        var outside = Path.Combine(root, "außerhalb");
        Directory.CreateDirectory(Destination);
        Directory.CreateDirectory(outside);

        try
        {
            Directory.CreateSymbolicLink(Path.Combine(Destination, "DOCS"), outside);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or PlatformNotSupportedException or IOException)
        {
            return;
        }

        var entry = new FileSystemEntry("escape.bin", "/DOCS/escape.bin", data.Length, false, false, null,
            FileSystemType.Unknown, DataAvailability.Allocated, [new DataRun(0, data.Length, false)], null, null);
        var item = new RecoveryItem(entry, RecoverabilityEvaluator.Evaluate(entry));

        var report = await Writer().RecoverAsync(new MemoryBlockSource(data), [item], Options());

        Assert.Equal(RecoveryOutcome.Failed, Assert.Single(report.Files).Outcome);
        Assert.Empty(Directory.GetFiles(outside));
    }

    [Fact]
    public async Task CancellationRemovesThePartialFile()
    {
        var data = ScanHelper.Pattern(1024).SelectMany(value => Enumerable.Repeat(value, 3 * 1024)).ToArray();
        var entry = new FileSystemEntry("big.bin", "/big.bin", data.Length, false, false, null, FileSystemType.Unknown, DataAvailability.Allocated, [new DataRun(0, data.Length, false)], null, null);
        var item = new RecoveryItem(entry, RecoverabilityEvaluator.Evaluate(entry));
        using var cancellation = new CancellationTokenSource();
        var source = new CancelAfterSource(new MemoryBlockSource(data), cancellation, 2);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Writer().RecoverAsync(source, [item], Options(), null, cancellation.Token));

        Assert.Empty(Directory.GetFiles(Destination, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ValidCarvedSignatureFindIsRecoveredAsRawBytes()
    {
        var data = ScanHelper.Pattern(1500);
        var source = new MemoryBlockSource(data);
        var carved = new StoredCarvedFile(0, data.Length, "PNG", "png", IntegrityStatus.Valid, null);

        var report = await Writer().RecoverCarvedAsync(source, [carved], Options());

        var result = Assert.Single(report.Files);
        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.Equal(data, await File.ReadAllBytesAsync(result.DestinationPath!));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(data)), result.Sha256);
    }

    [Fact]
    public async Task CarvedRecoveryOnTheSourceDiskIsRefused()
    {
        var data = ScanHelper.Pattern(1500);
        var source = new MemoryBlockSource(data);
        var carved = new StoredCarvedFile(0, data.Length, "PNG", "png", IntegrityStatus.Valid, null);
        var writer = Writer(new FakeDiskTopology { Resolver = _ => [2] });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            writer.RecoverCarvedAsync(source, [carved], Options(sourceDisks: [2])));

        Assert.False(Directory.Exists(Destination));
    }

    [Fact]
    public async Task SourceDataIsNotModified()
    {
        var (image, items, _) = await FatWithOneFile();
        var hashBefore = SHA256.HashData(image);

        await Writer().RecoverAsync(new MemoryBlockSource(image), items, Options());

        Assert.Equal(hashBefore, SHA256.HashData(image));
    }

    [Fact]
    public async Task ProgressEndsAtOneHundredPercent()
    {
        var (image, items, _) = await FatWithOneFile();
        var progress = new CollectingProgress();

        await Writer().RecoverAsync(new MemoryBlockSource(image), items, Options(), progress);

        Assert.NotEmpty(progress.Reports);
        Assert.Equal(1.0, progress.Reports[^1].Fraction);
    }

    [Fact]
    public async Task NoPartialFilesRemainAfterSuccessfulRecovery()
    {
        var (image, items, data) = await FatWithOneFile();

        var report = await Writer().RecoverAsync(new MemoryBlockSource(image), items, Options());

        Assert.Equal(1, report.Recovered);
        Assert.Empty(Directory.GetFiles(Destination, "*.partial", SearchOption.AllDirectories));
        Assert.Equal(data.Length, new FileInfo(Path.Combine(Destination, "A.BIN")).Length);
    }

    [Fact]
    public async Task NoPartialFilesRemainAfterSuccessfulCarvedRecovery()
    {
        var data = ScanHelper.Pattern(1500);
        var carved = new StoredCarvedFile(0, data.Length, "PNG", "png", IntegrityStatus.Valid, null);

        var report = await Writer().RecoverCarvedAsync(new MemoryBlockSource(data), [carved], Options());

        Assert.Equal(1, report.Recovered);
        Assert.Empty(Directory.GetFiles(Destination, "*.partial", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ExistingFilesAreNeverOverwritten()
    {
        var (image, items, data) = await FatWithOneFile();
        var existing = Path.Combine(Destination, "A.BIN");
        var original = "bestehende Datei"u8.ToArray();
        Directory.CreateDirectory(Destination);
        await File.WriteAllBytesAsync(existing, original);

        var report = await Writer().RecoverAsync(new MemoryBlockSource(image), items, Options());

        var result = Assert.Single(report.Files);
        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.NotEqual(existing, result.DestinationPath);
        Assert.Equal(original, await File.ReadAllBytesAsync(existing));
        Assert.Equal(data, await File.ReadAllBytesAsync(result.DestinationPath!));
    }

    [Fact]
    public async Task StalePartialFileFromAnEarlierRunIsNotTouched()
    {
        var (image, items, data) = await FatWithOneFile();
        var stale = Path.Combine(Destination, "A.BIN.partial");
        var junk = "unvollständig"u8.ToArray();
        Directory.CreateDirectory(Destination);
        await File.WriteAllBytesAsync(stale, junk);

        var report = await Writer().RecoverAsync(new MemoryBlockSource(image), items, Options());

        var result = Assert.Single(report.Files);
        Assert.Equal(RecoveryOutcome.Recovered, result.Outcome);
        Assert.Equal(junk, await File.ReadAllBytesAsync(stale));
        Assert.Equal(data, await File.ReadAllBytesAsync(result.DestinationPath!));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }

    private static RecoveryWriter Writer(FakeDiskTopology? topology = null) =>
        new(new SafetyAdvisor(topology ?? new FakeDiskTopology()));

    private RecoveryOptions Options(
        bool preserve = true,
        bool hash = true,
        bool skipDuplicates = false,
        bool includeDamaged = false,
        IReadOnlyCollection<int>? sourceDisks = null) =>
        new(Destination, preserve, hash, skipDuplicates, includeDamaged, sourceDisks ?? new[] { 2 }, null, NoAcknowledgements);

    private static async Task<List<RecoveryItem>> ItemsOf(byte[] image)
    {
        var entries = await ScanHelper.EnumerateAsync(new FatAnalyzer(FileSystemType.Fat16), image);

        return entries
            .Where(entry => !entry.IsDirectory)
            .Select(entry => new RecoveryItem(entry, RecoverabilityEvaluator.Evaluate(entry)))
            .ToList();
    }

    private static async Task<(byte[] Image, List<RecoveryItem> Items, byte[] Data)> FatWithOneFile()
    {
        var builder = new Fat16ImageBuilder();
        var data = ScanHelper.Pattern(700);
        builder.WriteData(2, data);
        builder.SetFat(2, 3);
        builder.SetFat(3, 0xFFFF);
        builder.AddEntry(0, "A.BIN", 0x20, 2, data.Length, false);

        return (builder.Image, await ItemsOf(builder.Image), data);
    }

    private sealed class CollectingProgress : IProgress<ScanProgress>
    {
        public List<ScanProgress> Reports { get; } = [];

        public void Report(ScanProgress value) => Reports.Add(value);
    }
}
