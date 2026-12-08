using RicoRecovery.App.Services;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;

namespace RicoRecovery.App.ViewModels;

public sealed class SourceItemViewModel
{
    private SourceItemViewModel(
        ScanSource source,
        string title,
        string subtitle,
        string sizeText,
        string glyph,
        IReadOnlyList<ChipViewModel> chips,
        bool isSystemDisk)
    {
        Source = source;
        Title = title;
        Subtitle = subtitle;
        SizeText = sizeText;
        Glyph = glyph;
        Chips = chips;
        IsSystemDisk = isSystemDisk;
    }

    public ScanSource Source { get; }

    public string Title { get; }

    public string Subtitle { get; }

    public string SizeText { get; }

    public string Glyph { get; }

    public IReadOnlyList<ChipViewModel> Chips { get; }

    public bool IsSystemDisk { get; }

    public bool IsImage => Source.IsImage;

    public static SourceItemViewModel FromDisk(PhysicalDiskInfo disk, IReadOnlyCollection<int> systemDisks)
    {
        var source = ScanSource.FromDisk(disk);
        var isSystem = systemDisks.Contains(disk.Index);
        var placement = disk.IsRemovable ? "Wechseldatenträger" : "Fest eingebaut";
        var chips = new List<ChipViewModel> { new(DiskFormatting.Bus(disk.BusType), "Neutral") };

        if (isSystem)
        {
            chips.Add(new ChipViewModel("Systemdatenträger", "Danger"));
        }

        if (disk.IsSolidState == true)
        {
            chips.Add(new ChipViewModel("SSD – TRIM möglich", "Warning"));
        }
        else if (disk.IsSolidState == false)
        {
            chips.Add(new ChipViewModel("HDD", "Neutral"));
        }

        chips.Add(new ChipViewModel($"Sektorgröße {disk.SectorSize} B", "Neutral"));

        return new SourceItemViewModel(
            source,
            source.DisplayName,
            $"{SizeFormatter.Format(disk.SizeBytes)} · {DiskFormatting.Bus(disk.BusType)} · {DiskFormatting.Media(disk)} · {placement}",
            SizeFormatter.Format(disk.SizeBytes),
            disk.IsRemovable ? "\uE88E" : "\uEDA2",
            chips,
            isSystem);
    }

    public static SourceItemViewModel FromImage(ScanSource source) =>
        new(
            source,
            "Abbild: " + source.DisplayName,
            $"{SizeFormatter.Format(source.Length)} · Abbilddatei, wird nur gelesen",
            SizeFormatter.Format(source.Length),
            "\uE8E5",
            [new ChipViewModel("Abbild", "Info"), new ChipViewModel("Nur lesend", "Success")],
            false);
}
