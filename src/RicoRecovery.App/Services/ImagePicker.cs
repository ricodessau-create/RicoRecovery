using System.IO;
using Microsoft.Win32;

namespace RicoRecovery.App.Services;

public static class ImagePicker
{
    public static ScanSource? Pick(out string? error)
    {
        error = null;

        var dialog = new OpenFileDialog
        {
            Title = "Abbilddatei öffnen",
            Filter = "Abbilddateien (*.img;*.dd;*.raw;*.bin;*.iso)|*.img;*.dd;*.raw;*.bin;*.iso|Alle Dateien (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        try
        {
            var source = ScanSource.FromImage(dialog.FileName);

            if (source.Length > 0)
            {
                return source;
            }

            error = "Die Abbilddatei ist leer.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = "Die Abbilddatei konnte nicht geöffnet werden: " + exception.Message;
        }

        return null;
    }
}
