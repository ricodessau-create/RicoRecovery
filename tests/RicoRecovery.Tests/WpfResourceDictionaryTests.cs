using System.Windows;
using System.Windows.Markup;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class WpfResourceDictionaryTests
{
    [Fact]
    public void SharedControlDictionary_LoadsInWpfRuntime()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var root = Path.Combine(AppContext.BaseDirectory, "Xaml");
                var merged = new ResourceDictionary();
                merged.MergedDictionaries.Add(Load(Path.Combine(root, "Colors.xaml")));
                merged.MergedDictionaries.Add(Load(Path.Combine(root, "Typography.xaml")));
                merged.MergedDictionaries.Add(Load(Path.Combine(root, "Controls.xaml")));

                foreach (var key in new[]
                {
                    "MethodCard", "StatusChip", "BannerInfo", "BannerWarning",
                    "BannerDanger", "BannerSuccess", "SeverityBanner",
                    "CardListBox", "CardListItem", "NavListBox", "NavItem"
                })
                {
                    Assert.True(merged.Contains(key), $"Missing WPF resource '{key}'.");
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null) throw new Xunit.Sdk.XunitException("WPF resource dictionary failed to load: " + failure);
    }

    private static ResourceDictionary Load(string path)
    {
        using var stream = File.OpenRead(path);
        return (ResourceDictionary)XamlReader.Load(stream);
    }
}
