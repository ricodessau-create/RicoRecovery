namespace RicoRecovery.Recovery;

public static class PathSecurity
{
    public static void EnsureNoReparsePoints(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        var volumeRoot = Path.GetPathRoot(fullPath);

        if (string.IsNullOrEmpty(volumeRoot))
        {
            throw new IOException("Der Pfad besitzt kein gültiges Stammverzeichnis.");
        }

        var current = volumeRoot;
        var remainder = fullPath[volumeRoot.Length..];

        foreach (var segment in remainder.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);

            FileAttributes attributes;

            try
            {
                attributes = File.GetAttributes(current);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                continue;
            }

            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException($"Der Pfad enthält einen symbolischen Link, eine Verzeichnis-Verknüpfung oder einen anderen Reparse Point: {current}");
            }
        }
    }
}
