using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using RicoRecovery.Core.Abstractions;
using RicoRecovery.Storage.Native;

namespace RicoRecovery.Storage;

public sealed class WindowsDiskTopology : IDiskTopology
{
    private const uint IoctlVolumeGetVolumeDiskExtents = 0x00560000;
    private const int ErrorMoreData = 234;
    private const int ExtentSize = 24;
    private const int InitialExtentBufferBytes = 1024;
    private const int MaximumExtentBufferBytes = 1 << 20;
    private const int MaximumPathBufferCharacters = 1024;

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

        if (!OperatingSystem.IsWindows() || !TryResolveVolumeMountPoint(path, out var mountPoint))
        {
            return Array.Empty<int>();
        }

        return QueryVolume(mountPoint);
    }

    public long? FreeBytes(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!OperatingSystem.IsWindows() || !TryResolveVolumeMountPoint(path, out var mountPoint))
        {
            return null;
        }

        try
        {
            return new DriveInfo(mountPoint).AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool TryResolveVolumeMountPoint(string path, out string mountPoint)
    {
        mountPoint = string.Empty;

        string candidate;
        try
        {
            candidate = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        // Destination folders may not exist yet. Resolve the closest existing parent so
        // mounted volumes such as C:\RecoveryTarget\ are not mistaken for C:\.
        while (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(candidate));
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            candidate = parent;
        }

        var buffer = new StringBuilder(MaximumPathBufferCharacters);
        if (!NativeMethods.GetVolumePathName(candidate, buffer, (uint)buffer.Capacity))
        {
            return false;
        }

        mountPoint = buffer.ToString();
        return !string.IsNullOrWhiteSpace(mountPoint);
    }

    private static int[] QueryVolume(string mountPoint)
    {
        var volumeName = new StringBuilder(MaximumPathBufferCharacters);
        if (!NativeMethods.GetVolumeNameForVolumeMountPoint(mountPoint, volumeName, (uint)volumeName.Capacity))
        {
            return Array.Empty<int>();
        }

        var devicePath = volumeName.ToString().TrimEnd('\\');
        if (string.IsNullOrWhiteSpace(devicePath))
        {
            return Array.Empty<int>();
        }

        using var handle = NativeMethods.CreateFile(
            devicePath,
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

        var outputSize = InitialExtentBufferBytes;
        while (outputSize <= MaximumExtentBufferBytes)
        {
            var output = new byte[outputSize];
            var ok = NativeMethods.DeviceIoControl(
                handle,
                IoctlVolumeGetVolumeDiskExtents,
                null,
                0,
                output,
                output.Length,
                out var returned,
                IntPtr.Zero);

            if (!ok)
            {
                if (Marshal.GetLastPInvokeError() == ErrorMoreData)
                {
                    outputSize = checked(outputSize * 2);
                    continue;
                }

                return Array.Empty<int>();
            }

            var available = Math.Min(returned, output.Length);
            if (available < 8)
            {
                return Array.Empty<int>();
            }

            var count = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(0, 4));
            var required = 8L + (long)count * ExtentSize;
            if (required > available)
            {
                return Array.Empty<int>();
            }

            var disks = new SortedSet<int>();
            for (var index = 0; index < count; index++)
            {
                var offset = checked(8 + (int)index * ExtentSize);
                disks.Add((int)BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(offset, 4)));
            }

            return disks.ToArray();
        }

        return Array.Empty<int>();
    }
}
