namespace RicoRecovery.Core.Safety;

public sealed record SafetyFinding(string Code, SafetySeverity Severity, string Message, bool RequiresAcknowledgement);
