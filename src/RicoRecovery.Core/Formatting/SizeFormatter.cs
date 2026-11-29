using System.Globalization;

namespace RicoRecovery.Core.Formatting;

public static class SizeFormatter
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];
    private static readonly NumberFormatInfo German = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    public static string Format(long bytes, bool binary = true)
    {
        var step = binary ? 1024.0 : 1000.0;
        var value = Math.Abs((double)bytes);
        var unit = 0;

        while (value >= step && unit < Units.Length - 1)
        {
            value /= step;
            unit++;
        }

        var number = unit == 0 ? value.ToString("0", German) : value.ToString("0.0", German);

        return (bytes < 0 ? "-" : string.Empty) + number + " " + Units[unit];
    }
}
