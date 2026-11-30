using RicoRecovery.Core.Evaluation;
using RicoRecovery.Core.Models;
using RicoRecovery.FileSystems.Fat;
using RicoRecovery.Recovery.Restore;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class FileValidatorTests
{
    [Fact]
    public async Task IntactDeletedFatPngIsVerifiedAndUpgraded()
    {
        var png = SampleFiles.Png();
        var builder = new Fat16ImageBuilder();
        builder.WriteData(5, png);
        builder.AddEntry(0, "PIC.PNG", 0x20, 5, png.Length, true);

        var entry = Assert.Single(await ScanHelper.EnumerateAsync(new FatAnalyzer(FileSystemType.Fat16), builder.Image));
        var validation = await new FileValidator().ValidateAsync(new MemoryBlockSource(builder.Image), entry);

        Assert.Equal(ContentValidation.Verified, validation);
        Assert.Equal(RecoverabilityStatus.Limited, RecoverabilityEvaluator.Evaluate(entry).Status);
        Assert.Equal(RecoverabilityStatus.VeryGood, RecoverabilityEvaluator.Evaluate(entry, validation).Status);
    }

    [Fact]
    public async Task CorruptedPngIsReportedAsDamaged()
    {
        var png = SampleFiles.Png();
        png[60] ^= 0xFF;

        var validation = await Validate(png);

        Assert.Equal(ContentValidation.Damaged, validation);
        Assert.Equal(RecoverabilityStatus.PartiallyDamaged, RecoverabilityEvaluator.Evaluate(Raw(png), validation).Status);
    }

    [Fact]
    public async Task JpegWithoutEndMarkerIsReportedAsTruncated()
    {
        var jpeg = SampleFiles.Jpeg();

        Assert.Equal(ContentValidation.Truncated, await Validate(jpeg[..^2]));
    }

    [Fact]
    public async Task TrailingBytesBeyondTheStructureAreASizeMismatch()
    {
        var png = SampleFiles.Png();
        var padded = SampleFiles.Concat(png, new byte[10]);

        Assert.Equal(ContentValidation.SizeMismatch, await Validate(padded));
    }

    [Fact]
    public async Task UnknownContentIsNotChecked()
    {
        Assert.Equal(ContentValidation.NotChecked, await Validate(ScanHelper.Pattern(600)));
    }

    [Fact]
    public async Task ResidentDataIsValidatedToo()
    {
        var gif = SampleFiles.Gif();
        var entry = Raw(gif) with { DataRuns = [], ResidentData = gif };

        var validation = await new FileValidator().ValidateAsync(new MemoryBlockSource([]), entry);

        Assert.Equal(ContentValidation.Verified, validation);
    }

    [Fact]
    public async Task DirectoriesAndEmptyFilesAreNotChecked()
    {
        var source = new MemoryBlockSource(new byte[512]);

        Assert.Equal(ContentValidation.NotChecked, await new FileValidator().ValidateAsync(source, Raw(new byte[512]) with { IsDirectory = true }));
        Assert.Equal(ContentValidation.NotChecked, await new FileValidator().ValidateAsync(source, Raw([])));
    }

    private static Task<ContentValidation> Validate(byte[] data) =>
        new FileValidator().ValidateAsync(new MemoryBlockSource(data), Raw(data));

    private static FileSystemEntry Raw(byte[] data) =>
        new(
            "x.bin",
            "/x.bin",
            data.Length,
            false,
            false,
            null,
            FileSystemType.Unknown,
            DataAvailability.Allocated,
            data.Length > 0 ? new[] { new DataRun(0, data.Length, false) } : Array.Empty<DataRun>(),
            null,
            null);
}
