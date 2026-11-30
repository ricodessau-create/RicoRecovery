using System.Text;
using RicoRecovery.Core.Models;
using RicoRecovery.Recovery.Restore;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class PreviewLoaderTests
{
    [Fact]
    public async Task PngIsClassifiedAsImageAndLoadedCompletely()
    {
        var png = SampleFiles.Png();

        var preview = await Load("bild.png", png);

        Assert.Equal(PreviewKind.Image, preview.Kind);
        Assert.Equal("png", preview.Extension);
        Assert.Equal(png, preview.Data);
        Assert.False(preview.IsTruncated);
        Assert.Null(preview.Warning);
    }

    [Fact]
    public async Task CarvedNamesWithoutKnownExtensionAreClassifiedBySignature()
    {
        var preview = await Load("Datei_0001", SampleFiles.Pdf());

        Assert.Equal(PreviewKind.Pdf, preview.Kind);
    }

    [Fact]
    public async Task VideoAndAudioAreRecognizedBySignature()
    {
        Assert.Equal(PreviewKind.Video, (await Load("x", SampleFiles.Mp4())).Kind);
        Assert.Equal(PreviewKind.Audio, (await Load("y", SampleFiles.Wav())).Kind);
    }

    [Fact]
    public async Task Utf8TextIsDecoded()
    {
        var data = Encoding.UTF8.GetBytes("Hallo Welt äöü");

        var preview = await Load("notizen.txt", data);

        Assert.Equal(PreviewKind.Text, preview.Kind);
        Assert.Equal("Hallo Welt äöü", preview.Text);
    }

    [Fact]
    public async Task Utf16TextWithBomIsDecoded()
    {
        var data = SampleFiles.Concat(SampleFiles.Bytes(0xFF, 0xFE), Encoding.Unicode.GetBytes("Grüße"));

        var preview = await Load("utf16.txt", data);

        Assert.Equal("Grüße", preview.Text);
    }

    [Fact]
    public async Task TextWithoutExtensionIsRecognizedByContent()
    {
        var preview = await Load("liesmich", Encoding.ASCII.GetBytes("Dies ist reiner Text.\r\nZweite Zeile."));

        Assert.Equal(PreviewKind.Text, preview.Kind);
        Assert.Contains("Zweite Zeile", preview.Text);
    }

    [Fact]
    public async Task LongTextIsTruncatedAtTheLimit()
    {
        var data = Encoding.ASCII.GetBytes(new string('a', 1000));

        var preview = await Load("lang.txt", data, new PreviewOptions(1024, 100, 64));

        Assert.True(preview.IsTruncated);
        Assert.Equal(100, preview.Text!.Length);
        Assert.NotNull(preview.Warning);
    }

    [Fact]
    public async Task BinaryContentGetsAHexDump()
    {
        var preview = await Load("x.dat", ScanHelper.Pattern(40));

        Assert.Equal(PreviewKind.Binary, preview.Kind);
        Assert.StartsWith(
            "00000000  00 01 02 03 04 05 06 07  08 09 0A 0B 0C 0D 0E 0F  |................|",
            preview.HexDump,
            StringComparison.Ordinal);
        Assert.Equal(3, preview.HexDump.Split('\n').Length);
    }

    [Fact]
    public async Task LargeBinaryFilesAreLoadedPartiallyWithAWarning()
    {
        var png = SampleFiles.Png();

        var preview = await Load("gross.png", png, new PreviewOptions(100, 100, 64));

        Assert.True(preview.IsTruncated);
        Assert.Equal(100, preview.Data.Length);
        Assert.NotNull(preview.Warning);
        Assert.Equal(png.Length, preview.TotalSize);
    }

    [Fact]
    public async Task EmptyFilesAndDirectoriesYieldAnEmptyPreview()
    {
        Assert.Equal(PreviewKind.Empty, (await Load("leer.txt", [])).Kind);

        var directory = Entry("ordner", new byte[10]) with { IsDirectory = true };
        var preview = await new PreviewLoader().LoadAsync(new MemoryBlockSource(new byte[10]), directory);

        Assert.Equal(PreviewKind.Empty, preview.Kind);
    }

    [Fact]
    public void HexDumpPadsTheLastLine()
    {
        var dump = PreviewFormatter.HexDump(SampleFiles.Bytes(0x41, 0x42, 0x43));

        Assert.Equal("00000000  41 42 43                                          |ABC|", dump);
    }

    private static Task<PreviewContent> Load(string name, byte[] data, PreviewOptions? options = null) =>
        new PreviewLoader().LoadAsync(new MemoryBlockSource(data), Entry(name, data), options);

    private static FileSystemEntry Entry(string name, byte[] data) =>
        new(
            name,
            "/" + name,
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
