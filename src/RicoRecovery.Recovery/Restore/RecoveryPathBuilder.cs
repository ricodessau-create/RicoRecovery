using System.Text;
using RicoRecovery.Core.Models;

namespace RicoRecovery.Recovery.Restore;

public static class RecoveryPathBuilder
{
    private const int MaxSegmentLength = 200;

    private static readonly char[] InvalidNameCharacters = Path.GetInvalidFileNameChars();

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static string BuildRelativePath(FileSystemEntry entry, bool preserveStructure)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var segments = entry.Path.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0)
        {
            segments = new[] { entry.Name };
        }

        var selected = preserveStructure ? segments : new[] { segments[^1] };

        return Path.Combine(selected.Select(SanitizeSegment).ToArray());
    }

    public static string SanitizeSegment(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var builder = new StringBuilder(name.Length);

        foreach (var character in name)
        {
            builder.Append(char.IsControl(character) || Array.IndexOf(InvalidNameCharacters, character) >= 0 ? '_' : character);
        }

        var text = builder.ToString().TrimStart(' ').TrimEnd('.', ' ');

        if (text.Length == 0)
        {
            return "_";
        }

        var dot = text.IndexOf('.');
        var stem = (dot < 0 ? text : text[..dot]).TrimEnd(' ');

        if (ReservedNames.Contains(stem))
        {
            text = "_" + text;
        }

        if (text.Length > MaxSegmentLength)
        {
            var extension = Path.GetExtension(text);

            if (extension.Length > 20)
            {
                extension = extension[..20];
            }

            var keep = MaxSegmentLength - extension.Length;

            if (char.IsHighSurrogate(text[keep - 1]))
            {
                keep--;
            }

            text = (text[..keep] + extension).TrimEnd('.', ' ');
        }

        return text;
    }
}
