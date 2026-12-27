using System.Xml.Linq;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class AppManifestTests
{
    private static readonly XNamespace Asm3 = "urn:schemas-microsoft-com:asm.v3";

    private static XDocument LoadManifest()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RicoRecovery.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        return XDocument.Load(Path.Combine(directory.FullName, "src", "RicoRecovery.App", "app.manifest"));
    }

    [Fact]
    public void ApplicationDoesNotRequestAdministratorRightsAtStartup()
    {
        var level = LoadManifest().Descendants(Asm3 + "requestedExecutionLevel").Single();

        Assert.Equal("asInvoker", (string?)level.Attribute("level"));
        Assert.Equal("false", (string?)level.Attribute("uiAccess"));
    }

    [Fact]
    public void ManifestKeepsDpiAwarenessAndLongPathSupport()
    {
        var text = LoadManifest().ToString();

        Assert.Contains("PerMonitorV2", text, StringComparison.Ordinal);
        Assert.Contains("longPathAware", text, StringComparison.Ordinal);
    }
}
