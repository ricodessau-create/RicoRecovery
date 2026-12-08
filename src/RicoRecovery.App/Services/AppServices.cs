using System.IO;
using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Safety;
using RicoRecovery.FileSystems;
using RicoRecovery.Recovery.Sessions;
using RicoRecovery.Storage;

namespace RicoRecovery.App.Services;

public sealed class AppServices
{
    public AppServices(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);

        DataDirectory = dataDirectory;
        Sessions = new SessionStore(Path.Combine(dataDirectory, "Sitzungen"));
        Registry = DefaultFileSystems.CreateRegistry();
        Topology = new WindowsDiskTopology();
        Safety = new SafetyAdvisor(Topology);
        Disks = new DiskEnumerator();
        Runner = new ScanSessionRunner(Sessions, Registry);
    }

    public string DataDirectory { get; }

    public SessionStore Sessions { get; }

    public FileSystemRegistry Registry { get; }

    public IDiskTopology Topology { get; }

    public SafetyAdvisor Safety { get; }

    public IDiskEnumerator Disks { get; }

    public ScanSessionRunner Runner { get; }

    public static string DefaultDataDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RicoRecovery");
}
