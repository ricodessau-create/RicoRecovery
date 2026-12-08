using RicoRecovery.Core.Models;

namespace RicoRecovery.App.ViewModels;

internal static class DiskFormatting
{
    public static string Bus(DiskBusType type) => type switch
    {
        DiskBusType.Usb => "USB",
        DiskBusType.Sata => "SATA",
        DiskBusType.Ata => "ATA",
        DiskBusType.Nvme => "NVMe",
        DiskBusType.Sd => "SD-Karte",
        DiskBusType.Mmc => "MMC-Karte",
        DiskBusType.Scsi => "SCSI",
        DiskBusType.Sas => "SAS",
        DiskBusType.Raid => "RAID",
        DiskBusType.IScsi => "iSCSI",
        DiskBusType.Virtual or DiskBusType.FileBackedVirtual => "Virtuell",
        _ => "Unbekannt"
    };

    public static string Media(PhysicalDiskInfo disk) => disk.IsSolidState switch
    {
        true => "Solid State",
        false => "Festplatte (HDD)",
        _ => "Medientyp unbekannt"
    };
}
