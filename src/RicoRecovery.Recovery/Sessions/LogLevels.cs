namespace RicoRecovery.Recovery.Sessions;

public static class LogLevels
{
    public const string Info = "Info";
    public const string Warning = "Warnung";
    public const string Error = "Fehler";

    public static int Rank(string level) => level switch
    {
        Warning => 1,
        Error => 2,
        _ => 0
    };
}
