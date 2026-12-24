using System.Windows.Media;
using System.Xml.Linq;

namespace AnikiVisualPackCreator.Services;

// Optional colours of the simple mode. Each one replaces a colour the palette already produces;
// while it is not chosen the pack is exactly the one made without it.
internal static class ExtraPaletteColors
{
    // Setting -> resource of the theme, label and description
    private static readonly Dictionary<string, (string Resource, string Label, string Description)> Settings = new()
    {
        ["TopBar"] = ("TopBar", "ExpertTopBar", "ExpertUsageTopBar"),
        ["PillBackground"] = ("AnikiPillBackgroundBrush", "ExpertPillBackground", "ExpertUsagePillBackground"),
        ["PillText"] = ("AnikiPillTextBrush", "ExpertPillText", "ExpertUsagePillText"),
        ["PanelBorder"] = ("MenuBorderBrush", "ExpertPanelBorder", "ExpertUsageMenuBorderBrush")
    };

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    internal static IEnumerable<string> Keys => Settings.Keys;
    internal static bool Contains(string key) => Settings.ContainsKey(key);
    internal static string Resource(string key) => Settings[key].Resource;
    internal static string Label(string key) => Settings[key].Label;
    internal static string Description(string key) => Settings[key].Description;

    internal static Dictionary<string, string> Clean(Dictionary<string, string>? colors) => (colors ?? new())
        .Where(pair => Contains(pair.Key) && ColorPackGeneratorService.IsValidMasterColor(pair.Value))
        .ToDictionary(pair => pair.Key, pair => ColorPackGeneratorService.NormalizeMasterColor(pair.Value));

    // Colours these settings have in a generated palette
    internal static Dictionary<string, string> Read(string xaml)
    {
        var resources = ExpertColorService.Resources(xaml);
        return Settings.ToDictionary(pair => pair.Key, pair =>
        {
            var resource = ExpertColorService.Resolve(resources[pair.Value.Resource], resources);
            var values = resource.DescendantsAndSelf().Attributes("Color").Select(attribute => attribute.Value).ToList();
            var color = Parse(values[values.Count / 2]);
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        });
    }

    // Transparency of the palette is kept, only the colour changes
    internal static string Apply(string xaml, Dictionary<string, string> colors)
    {
        colors = Clean(colors);
        if (colors.Count == 0) return xaml;
        var document = XDocument.Parse(xaml, LoadOptions.PreserveWhitespace);
        var resources = ExpertColorService.Resources(xaml);
        foreach (var (key, value) in colors)
        {
            var resource = Settings[key].Resource;
            var target = ExpertColorService.Resolve(resources[resource], resources);
            foreach (var attribute in target.DescendantsAndSelf().Attributes("Color")) attribute.Value = Tint(attribute.Value, value);
            document.Root!.Elements().Single(element => (string?)element.Attribute(X + "Key") == resource).ReplaceWith(target);
        }
        return document.ToString(SaveOptions.DisableFormatting);
    }

    private static Color Parse(string text) => (Color)ColorConverter.ConvertFromString(text.Trim());
    private static string Tint(string original, string value)
    {
        var color = Parse(value);
        return $"#{Parse(original).A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
    }
}
