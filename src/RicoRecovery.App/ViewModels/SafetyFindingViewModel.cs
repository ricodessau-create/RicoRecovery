using RicoRecovery.App.Mvvm;
using RicoRecovery.Core.Safety;

namespace RicoRecovery.App.ViewModels;

public sealed class SafetyFindingViewModel : ObservableObject
{
    private bool isAcknowledged;

    public SafetyFindingViewModel(SafetyFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);

        Finding = finding;
    }

    public SafetyFinding Finding { get; }

    public string Code => Finding.Code;

    public string Message => Finding.Message;

    public SafetySeverity Severity => Finding.Severity;

    public bool RequiresAcknowledgement => Finding.RequiresAcknowledgement;

    public string AcknowledgementText => Finding.Code switch
    {
        "SYSTEM_DISK" => "Ich verstehe das Risiko.",
        "OTHER_WRITERS" => "Ich habe andere Programme beendet und speichere nichts auf diesem Datenträger.",
        _ => "Verstanden."
    };

    public bool IsAcknowledged
    {
        get => isAcknowledged;
        set => SetProperty(ref isAcknowledged, value);
    }
}
