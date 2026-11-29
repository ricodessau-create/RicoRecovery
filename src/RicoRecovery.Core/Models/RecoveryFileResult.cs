namespace RicoRecovery.Core.Models;

public sealed record RecoveryReport(
    IReadOnlyList<RecoveryFileResult> Files,
    long BytesWritten,
    int Recovered,
    int Failed,
    int Skipped);
