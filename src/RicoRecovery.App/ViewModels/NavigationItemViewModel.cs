using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;

namespace RicoRecovery.App.ViewModels;

public sealed class NavigationItemViewModel : ObservableObject
{
    private readonly string? hint;
    private bool isEnabled;
    private bool isSelected;
    private string badge = string.Empty;

    public NavigationItemViewModel(PageId page, string title, string glyph, bool isEnabled, string? disabledHint = null)
    {
        Page = page;
        Title = title;
        Glyph = glyph;
        this.isEnabled = isEnabled;
        hint = disabledHint;
    }

    public PageId Page { get; }

    public string Title { get; }

    public string Glyph { get; }

    public string? DisabledHint => isEnabled ? null : hint;

    public bool IsEnabled
    {
        get => isEnabled;
        set
        {
            if (SetProperty(ref isEnabled, value))
            {
                OnPropertyChanged(nameof(DisabledHint));
            }
        }
    }

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }

    public string Badge
    {
        get => badge;
        set
        {
            if (SetProperty(ref badge, value))
            {
                OnPropertyChanged(nameof(HasBadge));
            }
        }
    }

    public bool HasBadge => badge.Length > 0;

    public void SetHint(string? message)
    {
        if (message is not null)
        {
            OnPropertyChanged(nameof(DisabledHint));
        }
    }
}
