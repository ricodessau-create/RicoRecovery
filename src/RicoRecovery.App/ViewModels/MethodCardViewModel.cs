using RicoRecovery.App.Mvvm;
using RicoRecovery.Core.Models;

namespace RicoRecovery.App.ViewModels;

public sealed class MethodCardViewModel : ObservableObject
{
    private bool isSelected;

    public MethodCardViewModel(ScanMethod method, string title, string description, string glyph, IReadOnlyList<ChipViewModel> chips)
    {
        Method = method;
        Title = title;
        Description = description;
        Glyph = glyph;
        Chips = chips;
    }

    public ScanMethod Method { get; }

    public string Title { get; }

    public string Description { get; }

    public string Glyph { get; }

    public IReadOnlyList<ChipViewModel> Chips { get; }

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
