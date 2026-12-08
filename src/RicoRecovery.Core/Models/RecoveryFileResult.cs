namespace RicoRecovery.Core.Models;

public sealed record RecoveryFileResult(
    string SourcePath,
    string? DestinationPath,
    RecoveryOutcome Outcome,
    long BytesWritten,
    long UnreadableBytes,
    string? Sha256,
    string? Message);
