namespace RicoRecovery.Core.Safety;

public sealed record SafetyReport(IReadOnlyList<SafetyFinding> Findings)
{
    public bool IsBlocked => Findings.Any(finding => finding.Severity == SafetySeverity.Block);

    public IReadOnlyList<SafetyFinding> PendingAcknowledgements(IReadOnlySet<string> acknowledged)
    {
        ArgumentNullException.ThrowIfNull(acknowledged);

        return Findings
            .Where(finding => finding.RequiresAcknowledgement && !acknowledged.Contains(finding.Code))
            .ToList();
    }

    public bool CanProceed(IReadOnlySet<string> acknowledged) =>
        !IsBlocked && PendingAcknowledgements(acknowledged).Count == 0;

    public static SafetyReport Combine(params SafetyReport[] reports)
    {
        ArgumentNullException.ThrowIfNull(reports);

        return new SafetyReport(reports.SelectMany(report => report.Findings).ToList());
    }
}
