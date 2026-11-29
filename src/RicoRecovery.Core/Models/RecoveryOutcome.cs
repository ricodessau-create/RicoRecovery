namespace RicoRecovery.Core.Models;

public enum RecoveryOutcome
{
    Recovered,
    RecoveredWithErrors,
    SkippedDuplicate,
    SkippedExcluded,
    Failed
}
