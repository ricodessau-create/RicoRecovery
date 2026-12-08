using RicoRecovery.App.Mvvm;

namespace RicoRecovery.App.ViewModels;

public sealed class ScopeOptionViewModel : ObservableObject
{
    private bool isSelected;

    public ScopeOptionViewModel(string text, long offset, long length, bool isWhole)
    {
        Text = text;
        Offset = offset;
        Length = length;
        IsWhole = isWhole;
    }

    public string Text { get; }

    public long Offset { get; }

    public long Length { get; }

    public bool IsWhole { get; }

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
