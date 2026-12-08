using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace RicoRecovery.Tests;

public sealed class XamlResourceTests
{
    private static readonly string XamlRoot = Path.Combine(AppContext.BaseDirectory, "Xaml");

    [Fact]
    public void SharedControlDictionary_IsWellFormed_AndContainsRequiredResources()
    {
        var document = XDocument.Load(Path.Combine(XamlRoot, "Controls.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var keys = document.Root!.Elements()
            .Select(element => (string?)element.Attribute(x + "Key"))
            .Where(key => key is not null)
            .ToHashSet(StringComparer.Ordinal);

        string[] required =
        [
            "MethodCard", "StatusChip", "BannerInfo", "BannerWarning",
            "BannerDanger", "BannerSuccess", "SeverityBanner",
            "CardListBox", "CardListItem", "NavListBox", "NavItem"
        ];

        var missing = required.Where(key => !keys.Contains(key)).ToArray();
        Assert.True(missing.Length == 0, "Missing shared XAML resources: " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryStaticResourceUsedByViews_IsDefinedByMergedDictionariesOrApplication()
    {
        var dictionaries = new[] { "Colors.xaml", "Typography.xaml", "Controls.xaml" };
        var defined = new HashSet<string>(StringComparer.Ordinal);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";

        foreach (var file in dictionaries)
        {
            var document = XDocument.Load(Path.Combine(XamlRoot, file));
            foreach (var element in document.Root!.Elements())
            {
                var key = (string?)element.Attribute(x + "Key");
                if (!string.IsNullOrWhiteSpace(key)) defined.Add(key);
            }
        }

        defined.UnionWith(["BoolToVisibility", "InverseBoolToVisibility", "NullToVisibility"]);
        var missing = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(Path.Combine(XamlRoot, "Views"), "*.xaml"))
        {
            var content = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(content, @"\{StaticResource\s+([^}\s]+)"))
            {
                var key = match.Groups[1].Value;
                if (!defined.Contains(key)) missing.Add($"{Path.GetFileName(file)}: {key}");
            }
            XDocument.Parse(content);
        }

        Assert.True(missing.Count == 0, "Unresolved StaticResource references: " + string.Join(", ", missing));
    }
}
