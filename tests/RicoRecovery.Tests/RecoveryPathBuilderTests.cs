using RicoRecovery.Core.Models;
using RicoRecovery.Recovery.Restore;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class RecoveryPathBuilderTests
{
    [Fact]
    public void StructureIsPreservedAsRelativePath()
    {
        var path = RecoveryPathBuilder.BuildRelativePath(Entry("IMG.JPG", "/DCIM/100CANON/IMG.JPG"), true);

        Assert.Equal(Path.Combine("DCIM", "100CANON", "IMG.JPG"), path);
    }

    [Fact]
    public void FlatModeKeepsOnlyTheFileName()
    {
        Assert.Equal("z.txt", RecoveryPathBuilder.BuildRelativePath(Entry("z.txt", "/x/y/z.txt"), false));
    }

    [Fact]
    public void CarvingPathsStayUsable()
    {
        var path = RecoveryPathBuilder.BuildRelativePath(Entry("Datei_0001.png", "/(Carving)/Image/Datei_0001.png"), true);

        Assert.Equal(Path.Combine("(Carving)", "Image", "Datei_0001.png"), path);
    }

    [Fact]
    public void InvalidCharactersAreReplaced()
    {
        Assert.Equal("a_b_c.txt", RecoveryPathBuilder.SanitizeSegment("a:b*c.txt"));
    }

    [Fact]
    public void TrailingDotsAndSpacesAreRemoved()
    {
        Assert.Equal("name", RecoveryPathBuilder.SanitizeSegment("name. "));
    }

    [Theory]
    [InlineData("CON.txt", "_CON.txt")]
    [InlineData("nul", "_nul")]
    [InlineData("com1.log", "_com1.log")]
    [InlineData("console.txt", "console.txt")]
    public void ReservedDeviceNamesAreEscaped(string name, string expected)
    {
        Assert.Equal(expected, RecoveryPathBuilder.SanitizeSegment(name));
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyOrDotSegmentsBecomeUnderscores(string name)
    {
        Assert.Equal("_", RecoveryPathBuilder.SanitizeSegment(name));
    }

    [Fact]
    public void TraversalSegmentsCannotLeaveTheTarget()
    {
        var path = RecoveryPathBuilder.BuildRelativePath(Entry("evil.txt", "/../../evil.txt"), true);

        Assert.Equal(Path.Combine("_", "_", "evil.txt"), path);
    }

    [Fact]
    public void LongNamesAreShortenedButKeepTheExtension()
    {
        var result = RecoveryPathBuilder.SanitizeSegment(new string('a', 300) + ".txt");

        Assert.Equal(200, result.Length);
        Assert.EndsWith(".txt", result, StringComparison.Ordinal);
    }

    private static FileSystemEntry Entry(string name, string path) =>
        new(name, path, 1, false, false, null, FileSystemType.Unknown, DataAvailability.Allocated, [], null, null);
}
