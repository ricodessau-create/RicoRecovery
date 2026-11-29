namespace RicoRecovery.Core.Models;

public sealed record RecoverabilityAssessment(RecoverabilityStatus Status, IReadOnlyList<string> Reasons)
{
    public string Title => Status switch
    {
        RecoverabilityStatus.VeryGood => "Sehr gute Wiederherstellungschance",
        RecoverabilityStatus.Limited => "Eingeschränkte Wiederherstellungschance",
        RecoverabilityStatus.Uncertain => "Unsichere Wiederherstellung",
        RecoverabilityStatus.PartiallyDamaged => "Teilweise beschädigt",
        _ => "Nicht rekonstruierbar"
    };
}
