using RicoRecovery.Core.Formatting;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class SizeFormatterTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(512L, "512 B")]
    [InlineData(1536L, "1,5 KB")]
    [InlineData(64_023_257_088L, "59,6 GB")]
    [InlineData(-2048L, "-2,0 KB")]
    public void BinaryUnitsUseGermanDecimalComma(long bytes, string expected)
    {
        Assert.Equal(expected, SizeFormatter.Format(bytes));
    }

    [Fact]
    public void DecimalUnitsDivideByOneThousand()
    {
        Assert.Equal("1,0 MB", SizeFormatter.Format(1_000_000, false));
    }
}
