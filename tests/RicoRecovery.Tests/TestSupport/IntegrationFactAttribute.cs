using Xunit;

namespace RicoRecovery.Tests.TestSupport;

public sealed class IntegrationFactAttribute : FactAttribute
{
    public const string Variable = "DATARESCUE_TEST_IMAGES";

    public IntegrationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = "Übersprungen: Die Umgebungsvariable DATARESCUE_TEST_IMAGES zeigt nicht auf ein Verzeichnis mit Testabbildern (erzeugt von tests/Integration/New-TestImages.ps1).";
        }
    }
}
