using System.Windows.Media;
using AnikiVisualPackCreator.Models;

namespace AnikiVisualPackCreator.Services;

// Simple mode: seven colours are chosen by the author, the others follow them while they stay automatic.
// The projects keep the resulting colours, so opening one never recomputes anything.
internal static class AutomaticPalette
{
    // Automatic colour -> main colours it is made from
    private static readonly Dictionary<string, string[]> Sources = new()
    {
        ["ActiveButtonText"] = ["ActiveButtons"],
        ["SecondaryText"] = ["PrimaryText", "Background", "Cards", "Menus"],
        ["PrimaryAccent"] = ["HighlightText"],
        ["SecondaryAccent"] = ["HighlightText"],
        ["Progress"] = ["HighlightText"],
        ["Bars"] = ["Menus"],
        ["Border"] = ["PrimaryText", "Cards"],
        ["Notifications"] = ["Cards"],
        ["OutgoingMessages"] = ["Cards", "HighlightText"],
        ["MenuHeader"] = ["Background"],
        ["CinematicOverlay"] = ["Background"],
        // Not listed in the simple mode
        ["Badges"] = ["Cards", "HighlightText"],
        ["ActionButtons"] = ["Background"]
    };

    internal static IEnumerable<string> Keys => Sources.Keys;
    internal static bool Supports(string key) => Sources.ContainsKey(key);
    internal static bool DependsOn(string key, string source) => Sources.TryGetValue(key, out var from) && from.Contains(source);

    // Palette of the projects made before the anthracite default theme
    private static readonly ColorPackPalette Previous = new();
    internal static string Default(string key) => Value(ColorPackPalette.Start, key);

    private static string Value(ColorPackPalette palette, string key) =>
        key == "ActiveButtonText" && palette.ActiveButtonText.Length == 0 ? palette.PrimaryText
        : (string)typeof(ColorPackPalette).GetProperty(key)!.GetValue(palette)!;

    // read gives the current main colours; untouched main colours give the original palette
    internal static string Compute(string key, Func<string, string> read)
    {
        foreach (var palette in new[] { ColorPackPalette.Start, Previous })
            if (Sources[key].All(source => string.Equals(read(source), Value(palette, source), StringComparison.OrdinalIgnoreCase)))
                return Value(palette, key);
        Color Read(string source) => (Color)ColorConverter.ConvertFromString(read(source));
        return key switch
        {
            "ActiveButtonText" => Contrast(Colors.Black, Read("ActiveButtons")) >= Contrast(Colors.White, Read("ActiveButtons")) ? "#000000" : "#FFFFFF",
            "SecondaryText" => Secondary(Read("PrimaryText"), Read("Background"), Read("Cards"), Read("Menus")),
            "Border" => Hex(Mix(Read("Cards"), Read("PrimaryText"), 0.12)),
            "OutgoingMessages" => Hex(Mix(Read("Cards"), Read("HighlightText"), 0.2)),
            "Badges" => Hex(Mix(Read("Cards"), Read("HighlightText"), 0.35)),
            _ => Hex(Read(Sources[key][0]))
        };
    }

    // A softer main text, as long as it stays readable on every surface
    private static string Secondary(Color text, params Color[] surfaces)
    {
        for (var amount = 0.2; amount > 0.01; amount -= 0.04)
        {
            var soft = Mix(text, surfaces[0], amount);
            if (surfaces.All(surface => Contrast(soft, surface) >= 4.5)) return Hex(soft);
        }
        return Hex(text);
    }

    private static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
        (byte)Math.Round(from.R + (to.R - from.R) * amount),
        (byte)Math.Round(from.G + (to.G - from.G) * amount),
        (byte)Math.Round(from.B + (to.B - from.B) * amount));

    private static double Contrast(Color a, Color b)
    {
        static double Luminance(Color color)
        {
            static double Linear(byte value)
            {
                var channel = value / 255.0;
                return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }
        double first = Luminance(a), second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }
}
