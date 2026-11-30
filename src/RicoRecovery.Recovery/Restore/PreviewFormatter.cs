using System.Text;

namespace RicoRecovery.Recovery.Restore;

public static class PreviewFormatter
{
    public static string HexDump(ReadOnlySpan<byte> data)
    {
        var builder = new StringBuilder();

        for (var offset = 0; offset < data.Length; offset += 16)
        {
            var count = Math.Min(16, data.Length - offset);

            builder.Append(offset.ToString("X8")).Append("  ");

            for (var index = 0; index < 16; index++)
            {
                builder.Append(index < count ? data[offset + index].ToString("X2") : "  ").Append(' ');

                if (index == 7)
                {
                    builder.Append(' ');
                }
            }

            builder.Append(" |");

            for (var index = 0; index < count; index++)
            {
                var value = data[offset + index];
                builder.Append(value >= 0x20 && value < 0x7F ? (char)value : '.');
            }

            builder.Append('|');

            if (offset + 16 < data.Length)
            {
                builder.Append('\n');
            }
        }

        return builder.ToString();
    }
}
