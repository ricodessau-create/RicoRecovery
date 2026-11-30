using System.Text;
using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Models;
using RicoRecovery.FileSystems;
using RicoRecovery.Recovery.Carving;

namespace RicoRecovery.Recovery.Restore;

public sealed class PreviewLoader
{
    private static readonly Dictionary<string, PreviewKind> KindsByExtension = BuildKinds();

    private readonly SignatureMatcher matcher;

    public PreviewLoader(IReadOnlyList<FileSignature>? signatures = null)
    {
        matcher = new SignatureMatcher(signatures ?? SignatureCatalog.All);
    }

    public async Task<PreviewContent> LoadAsync(
        IBlockSource source,
        FileSystemEntry entry,
        PreviewOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entry);

        var effective = options ?? PreviewOptions.Default;
        var byName = ExtensionOf(entry.Name);

        if (entry.IsDirectory || entry.Size <= 0)
        {
            return new PreviewContent(PreviewKind.Empty, byName, [], null, string.Empty, false, entry.Size, null);
        }

        var headLimit = Math.Max(Math.Max(effective.HexBytes, matcher.WindowBytes), 4096);
        var head = await ReadAsync(source, entry, headLimit, cancellationToken).ConfigureAwait(false);
        var signature = matcher.Match(head);
        var extension = KindsByExtension.ContainsKey(byName) ? byName : signature?.Extension ?? byName;
        var kind = KindsByExtension.TryGetValue(extension, out var known) ? known : PreviewKind.Binary;

        if (kind == PreviewKind.Binary && LooksLikeText(head))
        {
            kind = PreviewKind.Text;
        }

        if (kind == PreviewKind.Text)
        {
            var bytes = await ReadAsync(source, entry, effective.MaxTextBytes, cancellationToken).ConfigureAwait(false);
            var truncated = entry.Size > effective.MaxTextBytes;

            return new PreviewContent(
                kind,
                extension,
                bytes,
                DecodeText(bytes),
                string.Empty,
                truncated,
                entry.Size,
                truncated ? "Die Textdatei ist größer als die Vorschaugrenze und wird nur teilweise angezeigt." : null);
        }

        if (kind != PreviewKind.Binary)
        {
            var bytes = await ReadAsync(source, entry, effective.MaxBinaryBytes, cancellationToken).ConfigureAwait(false);
            var truncated = entry.Size > effective.MaxBinaryBytes;

            return new PreviewContent(
                kind,
                extension,
                bytes,
                null,
                string.Empty,
                truncated,
                entry.Size,
                truncated ? "Die Datei ist größer als die Vorschaugrenze und wird nur teilweise geladen." : null);
        }

        var hexLength = Math.Min(head.Length, effective.HexBytes);

        return new PreviewContent(
            PreviewKind.Binary,
            extension,
            head[..hexLength],
            null,
            PreviewFormatter.HexDump(head.AsSpan(0, hexLength)),
            entry.Size > hexLength,
            entry.Size,
            null);
    }

    private static async Task<byte[]> ReadAsync(IBlockSource source, FileSystemEntry entry, long limit, CancellationToken cancellationToken)
    {
        var limited = entry with { Size = Math.Min(entry.Size, limit) };

        using var stream = new MemoryStream();

        await EntryContentReader.CopyToAsync(source, limited, stream, cancellationToken).ConfigureAwait(false);

        return stream.ToArray();
    }

    private static string DecodeText(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        }

        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        }

        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        }

        var utf8 = Encoding.UTF8.GetString(data);
        var invalid = utf8.Count(character => character == '\uFFFD');

        return invalid > 0 && invalid * 100 > utf8.Length ? Encoding.Latin1.GetString(data) : utf8;
    }

    private static bool LooksLikeText(byte[] head)
    {
        if (head.Length == 0)
        {
            return false;
        }

        if (head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF)
        {
            return true;
        }

        if (head.Length >= 2 && ((head[0] == 0xFF && head[1] == 0xFE) || (head[0] == 0xFE && head[1] == 0xFF)))
        {
            return true;
        }

        var printable = 0;

        foreach (var value in head)
        {
            if (value == 0)
            {
                return false;
            }

            if (value is 0x09 or 0x0A or 0x0D || (value >= 0x20 && value < 0x7F) || value >= 0x80)
            {
                printable++;
            }
        }

        return printable * 100 >= head.Length * 95;
    }

    private static string ExtensionOf(string name)
    {
        var extension = Path.GetExtension(name);

        return extension.Length > 1 ? extension[1..].ToLowerInvariant() : string.Empty;
    }

    private static Dictionary<string, PreviewKind> BuildKinds()
    {
        var map = new Dictionary<string, PreviewKind>();

        Add(map, PreviewKind.Image, "jpg", "jpeg", "png", "gif", "bmp", "tif", "tiff");
        Add(map, PreviewKind.Pdf, "pdf");
        Add(map, PreviewKind.Audio, "mp3", "wav", "flac", "aac", "ogg", "m4a");
        Add(map, PreviewKind.Video, "mp4", "mov", "m4v", "3gp", "avi", "mkv", "webm", "mpg", "mpeg");
        Add(map, PreviewKind.Text, "txt", "log", "csv", "json", "xml", "html", "htm", "md", "ini", "cfg", "bat", "cs", "py", "js", "css");

        return map;
    }

    private static void Add(Dictionary<string, PreviewKind> map, PreviewKind kind, params string[] extensions)
    {
        foreach (var extension in extensions)
        {
            map[extension] = kind;
        }
    }
}
