namespace RicoRecovery.Core.Models;

public sealed record PreviewContent(
    PreviewKind Kind,
    string Extension,
    byte[] Data,
    string? Text,
    string HexDump,
    bool IsTruncated,
    long TotalSize,
    string? Warning);
