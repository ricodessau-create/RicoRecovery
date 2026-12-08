using RicoRecovery.App.Mvvm;

namespace RicoRecovery.App.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    private string title;
    private string subtitle;

    protected PageViewModel(string title, string subtitle)
    {
        this.title = title;
        this.subtitle = subtitle;
    }

    public string Title
    {
        get => title;
        protected set => SetProperty(ref title, value);
    }

    public string Subtitle
    {
        get => subtitle;
        protected set => SetProperty(ref subtitle, value);
    }

    public virtual void OnNavigatedTo()
    {
    }
}
