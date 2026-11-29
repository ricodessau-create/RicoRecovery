using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Principal;
using RicoRecovery.Core.Abstractions;
using RicoRecovery.Storage.Native;

namespace RicoRecovery.Storage;

public sealed class WindowsDiskTopology : IDiskTopology
{
    private const uint IoctlVolumeGetVolumeDiskExtents = 0x00560000;
    private const int ErrorMoreData = 234;
    private const int ExtentSize = 24;

    public bool IsAdministrator
    {
        get
        {
            if (!OperatingSystem.IsWindows())
            {
                return false;
            }

            using var identity = WindowsIdentity.GetCurrent();

            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public IReadOnlyCollection<int> SystemDiskIndices
    {
        get
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            return string.IsNullOrEmpty(windows) ? Array.Empty<int>() : DiskIndicesOfPath(windows);
        }
    }

    public IReadOnlyCollection<int> DiskIndicesOfPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!OperatingSystem.IsWindows())
        {
            return Array.Empty<int>();
        }

        string root;

        try
        {
            root = Path.GetPathRoot(Path.GetFullPath(path)) ?? string.Empty;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Array.Empty<int>();
        }

        return root.Length >= 2 && root[1] == ':' ? QueryVolume(root[0]) : Array.Empty<int>();
    }

    public long? FreeBytes(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));

            if (string.IsNullOrEmpty(root))
            {
                return null;
            }

            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int[] QueryVolume(char letter)
    {
        using var handle = NativeMethods.CreateFile(
            $@"\\.\{char.ToUpperInvariant(letter)}:",
            0,
            NativeMethods.FileShareRead | NativeMethods.FileShareWrite,
            IntPtr.Zero,
            NativeMethods.OpenExisting,
            0,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            return Array.Empty<int>();
        }

        var output = new byte[1024];

        var ok = NativeMethods.DeviceIoControl(
            handle,
            IoctlVolumeGetVolumeDiskExtents,
            null,
            0,
            output,
            output.Length,
            out var returned,
            IntPtr.Zero);

        if (!ok && Marshal.GetLastPInvokeError() != ErrorMoreData)
        {
            return Array.Empty<int>();
        }

        var available = Math.Min(returned, output.Length);

        if (available < 8)
        {
            return Array.Empty<int>();
        }

        var count = (int)BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(0));
        var disks = new SortedSet<int>();

        for (var index = 0; index < count && 8 + index * ExtentSize + 4 <= available; index++)
        {
            disks.Add((int)BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(8 + index * ExtentSize)));
        }

        return disks.ToArray();
    }
}
