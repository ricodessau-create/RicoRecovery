using RicoRecovery.Core.Evaluation;
using RicoRecovery.Core.Models;
using RicoRecovery.Recovery.Carving;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class RecoverabilityEvaluatorTests
{
    [Fact]
    public void AllocatedFileWithCompleteRunsIsVeryGood()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Allocated));

        Assert.Equal(RecoverabilityStatus.VeryGood, result.Status);
        Assert.Equal("Sehr gute Wiederherstellungschance", result.Title);
        Assert.NotEmpty(result.Reasons);
    }

    [Fact]
    public void DeletedNtfsFileWithFreeClustersIsVeryGood()
    {
        Assert.Equal(RecoverabilityStatus.VeryGood, RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Unallocated)).Status);
    }

    [Theory]
    [InlineData(FileSystemType.Fat16)]
    [InlineData(FileSystemType.Fat32)]
    public void DeletedFatFileIsLimitedBecauseTheChainIsAssumed(FileSystemType fileSystem)
    {
        Assert.Equal(RecoverabilityStatus.Limited, RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Unallocated, fileSystem)).Status);
    }

    [Fact]
    public void PartiallyReusedClustersMeanPartialDamage()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.PartiallyReallocated));

        Assert.Equal(RecoverabilityStatus.PartiallyDamaged, result.Status);
        Assert.Equal("Teilweise beschädigt", result.Title);
    }

    [Fact]
    public void FullyReusedClustersAreNotReconstructable()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Reallocated));

        Assert.Equal(RecoverabilityStatus.NotReconstructable, result.Status);
        Assert.Equal("Nicht rekonstruierbar", result.Title);
    }

    [Fact]
    public void UnknownAvailabilityIsUncertain()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Unknown));

        Assert.Equal(RecoverabilityStatus.Uncertain, result.Status);
        Assert.Equal("Unsichere Wiederherstellung", result.Title);
    }

    [Fact]
    public void MissingRunsAreNotReconstructableAndKeepTheNote()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Unknown, runLength: 0, note: "Komprimierte NTFS-Dateien werden nicht unterstützt."));

        Assert.Equal(RecoverabilityStatus.NotReconstructable, result.Status);
        Assert.Contains(result.Reasons, reason => reason.Contains("Komprimierte"));
    }

    [Fact]
    public void RunsThatCoverOnlyPartOfTheFileMeanPartialDamage()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Allocated, runLength: 400));

        Assert.Equal(RecoverabilityStatus.PartiallyDamaged, result.Status);
    }

    [Fact]
    public void ResidentDataIsVeryGood()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Unallocated, size: 10, runLength: 0, resident: new byte[10]));

        Assert.Equal(RecoverabilityStatus.VeryGood, result.Status);
    }

    [Fact]
    public void EmptyFilesAndDirectoriesAreVeryGood()
    {
        Assert.Equal(RecoverabilityStatus.VeryGood, RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Allocated, size: 0, runLength: 0)).Status);

        var directory = Entry(DataAvailability.Allocated) with { IsDirectory = true };

        Assert.Equal(RecoverabilityStatus.VeryGood, RecoverabilityEvaluator.Evaluate(directory).Status);
    }

    [Fact]
    public void VerifiedStructureUpgradesALimitedFatFile()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Unallocated, FileSystemType.Fat16), ContentValidation.Verified);

        Assert.Equal(RecoverabilityStatus.VeryGood, result.Status);
    }

    [Fact]
    public void VerifiedStructureNeverUpgradesPartialDamage()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.PartiallyReallocated), ContentValidation.Verified);

        Assert.Equal(RecoverabilityStatus.PartiallyDamaged, result.Status);
    }

    [Theory]
    [InlineData(ContentValidation.Damaged)]
    [InlineData(ContentValidation.Truncated)]
    public void FailedValidationDowngradesAnAllocatedFile(ContentValidation validation)
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Allocated), validation);

        Assert.Equal(RecoverabilityStatus.PartiallyDamaged, result.Status);
    }

    [Fact]
    public void SizeMismatchKeepsTheStatusButAddsAReason()
    {
        var result = RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Allocated), ContentValidation.SizeMismatch);

        Assert.Equal(RecoverabilityStatus.VeryGood, result.Status);
        Assert.Equal(2, result.Reasons.Count);
    }

    [Fact]
    public void UnreadableBytesDowngradeButNeverResurrect()
    {
        Assert.Equal(
            RecoverabilityStatus.PartiallyDamaged,
            RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Allocated), ContentValidation.NotChecked, 512).Status);

        Assert.Equal(
            RecoverabilityStatus.NotReconstructable,
            RecoverabilityEvaluator.Evaluate(Entry(DataAvailability.Reallocated), ContentValidation.NotChecked, 512).Status);
    }

    [Theory]
    [InlineData(IntegrityStatus.Valid, RecoverabilityStatus.VeryGood)]
    [InlineData(IntegrityStatus.Plausible, RecoverabilityStatus.Limited)]
    [InlineData(IntegrityStatus.Truncated, RecoverabilityStatus.PartiallyDamaged)]
    [InlineData(IntegrityStatus.Damaged, RecoverabilityStatus.PartiallyDamaged)]
    [InlineData(IntegrityStatus.Unverified, RecoverabilityStatus.Uncertain)]
    public void CarvedFilesAreRatedByTheirIntegrity(IntegrityStatus integrity, RecoverabilityStatus expected)
    {
        var carved = new CarvedFile(0, 100, SignatureCatalog.All[0], "jpg", integrity, null);

        Assert.Equal(expected, RecoverabilityEvaluator.Evaluate(carved).Status);
    }

    [Fact]
    public void ReconstructedFilesAreRatedByTheValidationStrength()
    {
        var runs = new[] { new DataRun(0, 100, false) };
        var valid = new ReconstructedFile(runs, 100, SignatureCatalog.All[1], "png", IntegrityStatus.Valid, ReconstructionMethod.BifragmentGap, "x");
        var plausible = valid with { Integrity = IntegrityStatus.Plausible };

        Assert.Equal(RecoverabilityStatus.VeryGood, RecoverabilityEvaluator.Evaluate(valid).Status);
        Assert.Equal(RecoverabilityStatus.Limited, RecoverabilityEvaluator.Evaluate(plausible).Status);
    }

    private static FileSystemEntry Entry(
        DataAvailability availability,
        FileSystemType fileSystem = FileSystemType.Ntfs,
        long size = 1000,
        long runLength = 1000,
        byte[]? resident = null,
        string? note = null)
    {
        IReadOnlyList<DataRun> runs = runLength > 0 ? new[] { new DataRun(0, runLength, false) } : Array.Empty<DataRun>();

        return new FileSystemEntry("a.bin", "/a.bin", size, false, availability != DataAvailability.Allocated, null, fileSystem, availability, runs, resident, note);
    }
}
