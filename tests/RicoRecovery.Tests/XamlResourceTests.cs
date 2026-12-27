using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace RicoRecovery.Tests;

public sealed partial class XamlResourceTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string AppDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RicoRecovery.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        return Path.Combine(directory.FullName, "src", "RicoRecovery.App");
    }

    private static string[] ThemeFiles() => Directory.GetFiles(Path.Combine(AppDirectory(), "Theme"), "*.xaml");

    private static string[] AllXamlFiles() =>
    [
        .. ThemeFiles(),
        .. Directory.GetFiles(Path.Combine(AppDirectory(), "Views"), "*.xaml"),
        Path.Combine(AppDirectory(), "App.xaml")
    ];

    private static HashSet<string> KeysOf(string path) =>
        XDocument.Load(path).Descendants()
            .Select(element => (string?)element.Attribute(Xaml + "Key"))
            .Where(key => !string.IsNullOrEmpty(key))
            .Select(key => key!)
            .ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"\{StaticResource\s+([^}\s]+)")]
    private static partial Regex StaticResourcePattern();

    [Fact]
    public void EveryXamlFileIsWellFormedXml()
    {
        var broken = new List<string>();

        foreach (var file in AllXamlFiles())
        {
            try
            {
                XDocument.Load(file);
            }
            catch (System.Xml.XmlException exception)
            {
                broken.Add($"{Path.GetFileName(file)}: {exception.Message}");
            }
        }

        Assert.True(broken.Count == 0, "Ungültige XAML-Dateien: " + string.Join("; ", broken));
    }

    [Fact]
    public void EveryStaticResourceReferenceIsDefined()
    {
        var shared = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in ThemeFiles())
        {
            shared.UnionWith(KeysOf(file));
        }

        shared.UnionWith(KeysOf(Path.Combine(AppDirectory(), "App.xaml")));

        var missing = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in AllXamlFiles())
        {
            var local = KeysOf(file);

            foreach (Match match in StaticResourcePattern().Matches(File.ReadAllText(file)))
            {
                var key = match.Groups[1].Value;

                if (!shared.Contains(key) && !local.Contains(key))
                {
                    missing.Add($"{Path.GetFileName(file)}: {key}");
                }
            }
        }

        Assert.True(missing.Count == 0, "Nicht definierte StaticResource-Verweise: " + string.Join(", ", missing));
    }

    [Fact]
    public void AppMergesExactlyTheThemeDictionariesThatExist()
    {
        var app = XDocument.Load(Path.Combine(AppDirectory(), "App.xaml"));

        var merged = app.Descendants()
            .Where(element => element.Name.LocalName == "ResourceDictionary")
            .Select(element => (string?)element.Attribute("Source"))
            .Where(source => source is not null)
            .Select(source => Path.GetFileName(source!)!)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var existing = ThemeFiles().Select(file => Path.GetFileName(file)!).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(existing, merged);
    }

    [Fact]
    public void EveryPageViewModelHasADataTemplateInTheMainWindow()
    {
        var window = File.ReadAllText(Path.Combine(AppDirectory(), "Views", "MainWindow.xaml"));
        var pattern = new Regex(@"class\s+(\w+)\s*:\s*PageViewModel");
        var missing = new List<string>();

        foreach (var file in Directory.GetFiles(Path.Combine(AppDirectory(), "ViewModels"), "*.cs"))
        {
            foreach (Match match in pattern.Matches(File.ReadAllText(file)))
            {
                if (!window.Contains("vm:" + match.Groups[1].Value, StringComparison.Ordinal))
                {
                    missing.Add(match.Groups[1].Value);
                }
            }
        }

        Assert.True(missing.Count == 0, "Seiten ohne DataTemplate: " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryViewLoadsItsXaml()
    {
        var missing = Directory.GetFiles(Path.Combine(AppDirectory(), "Views"), "*.xaml")
            .Where(view => !File.Exists(view + ".cs") || !File.ReadAllText(view + ".cs").Contains("InitializeComponent", StringComparison.Ordinal))
            .Select(view => Path.GetFileName(view))
            .ToList();

        Assert.True(missing.Count == 0, "Ansichten ohne InitializeComponent: " + string.Join(", ", missing));
    }
}
