using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace RicoRecovery.App.Services;

public static class ElevationService
{
    public static bool TryRestartAsAdministrator(out string? error)
    {
        error = null;

        var path = Environment.ProcessPath;

        if (string.IsNullOrEmpty(path))
        {
            error = "Der Programmpfad konnte nicht ermittelt werden.";

            return false;
        }

        try
        {
            using var started = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas" });

            Application.Current.Shutdown();

            return true;
        }
        catch (Win32Exception)
        {
            error = "Der Neustart als Administrator wurde abgebrochen.";

            return false;
        }
    }
}
