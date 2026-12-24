using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace AnikiVisualPackCreator.Services;

internal enum CreatorAppearance { System = 0, Light = 1, Dark = 2, Default = 4 }

internal sealed record CreatorWindowPlacement(string Monitor, int X, int Y, int Width, int Height);

internal sealed record CreatorPreferences(CreatorAppearance Appearance = CreatorAppearance.Default,
    bool StartMaximized = true, bool CheckUpdatesOnStartup = true)
{
    public bool ShowRecentProjects { get; init; } = true;
    public bool RememberWindowPlacement { get; init; } = true;
    public CreatorWindowPlacement? WindowPlacement { get; init; }
    public string? Language { get; init; }
    public string? ExportDirectory { get; init; }
    public bool OfferProjectSaveOnExport { get; init; } = true;

    internal string ExportInitialDirectory => Directory.Exists(ExportDirectory) ? ExportDirectory! : string.Empty;

    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnikiPackCreator", "preferences.json");

    internal static CreatorPreferences Current { get; private set; } = new();

    internal static void Load()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                Current = JsonSerializer.Deserialize<CreatorPreferences>(File.ReadAllText(SettingsFile)) ?? new();
                if (!Enum.IsDefined(Current.Appearance))
                    Current = Current with { Appearance = CreatorAppearance.Default };
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

    internal static void Save(CreatorPreferences preferences)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        var temporary = SettingsFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(preferences));
            File.Move(temporary, SettingsFile, overwrite: true);
            Current = preferences;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

internal static class CreatorTheme
{
    private static readonly Dictionary<string, string> LightColors = new()
    {
        ["HomeSurfaceBrush"] = "#F5F5F7",
        ["WindowBrush"] = "#F5F5F7",
        ["PanelBrush"] = "#FFFFFF",
        ["PanelAltBrush"] = "#F8F8FA",
        ["BorderBrush"] = "#D5D8E0",
        ["TextBrush"] = "#1D1D1F",
        ["MutedTextBrush"] = "#50545D",
        ["AccentBrush"] = "#005FB8",
        ["CyanBrush"] = "#08717E",
        ["FieldBrush"] = "#F5F5F7",
        ["ActionSurfaceBrush"] = "#F3F3F6",
        ["SelectedSurfaceBrush"] = "#E5EFFF",
        ["TrackBrush"] = "#BBC1CC",
        ["SuccessTextBrush"] = "#176741",
        ["WarningTextBrush"] = "#815014",
        ["DangerTextBrush"] = "#9A3343",
        ["HoverOverlayBrush"] = "#11273E",
        ["PreviewBackdropBrush"] = "#EBEDF1",
        ["DropSurfaceBrush"] = "#F8F8FA",
        ["WarningSurfaceBrush"] = "#FFF4DD",
        ["WarningBorderBrush"] = "#BD9052",
        ["BrandBackdropBrush"] = "#20334C",
        ["AccentFillBrush"] = "#0066CC",
        ["AccentHoverBrush"] = "#0058B5",
        ["AccentContentBrush"] = "#FFFFFF",
        ["HoverSurfaceBrush"] = "#E8E9EE",
        ["PressedSurfaceBrush"] = "#DEE5EF",
        ["DangerSurfaceBrush"] = "#FCEAEC",
        ["DangerHoverBrush"] = "#FBE6E8",
        ["DangerPressedBrush"] = "#F6DCE0",
        ["DangerBorderBrush"] = "#CC8D96",
        ["SuccessSurfaceBrush"] = "#E8F5ED"
    };

    private static readonly Dictionary<string, string> DarkColors = new()
    {
        ["HomeSurfaceBrush"] = "#1C1C1E",
        ["WindowBrush"] = "#1C1C1E",
        ["PanelBrush"] = "#252527",
        ["PanelAltBrush"] = "#202022",
        ["BorderBrush"] = "#454549",
        ["TextBrush"] = "#F5F5F7",
        ["MutedTextBrush"] = "#B8B8BF",
        ["AccentBrush"] = "#80BDFF",
        ["CyanBrush"] = "#74CEE0",
        ["FieldBrush"] = "#1F1F21",
        ["ActionSurfaceBrush"] = "#303033",
        ["SelectedSurfaceBrush"] = "#263F5B",
        ["TrackBrush"] = "#535358",
        ["SuccessTextBrush"] = "#95DDB2",
        ["WarningTextBrush"] = "#F1BE80",
        ["DangerTextBrush"] = "#FFA6AD",
        ["HoverOverlayBrush"] = "#FFFFFF",
        ["PreviewBackdropBrush"] = "#19191B",
        ["DropSurfaceBrush"] = "#222224",
        ["WarningSurfaceBrush"] = "#382C20",
        ["WarningBorderBrush"] = "#99734C",
        ["BrandBackdropBrush"] = "Transparent",
        ["AccentFillBrush"] = "#146CC1",
        ["AccentHoverBrush"] = "#1974CA",
        ["AccentContentBrush"] = "#FFFFFF",
        ["HoverSurfaceBrush"] = "#37373A",
        ["PressedSurfaceBrush"] = "#414145",
        ["DangerSurfaceBrush"] = "#422B30",
        ["DangerHoverBrush"] = "#4A3036",
        ["DangerPressedBrush"] = "#583840",
        ["DangerBorderBrush"] = "#AC6872",
        ["SuccessSurfaceBrush"] = "#25382E"
    };

    private static readonly Dictionary<string, Brush> BaseBrushes = new();
    private static ResourceDictionary? anikiBrushes;
    private static CreatorAppearance? appliedAppearance;
    internal static bool IsLight => appliedAppearance == CreatorAppearance.Light;

    internal static void Apply()
    {
        var resources = Application.Current.Resources;
        var appearance = CreatorPreferences.Current.Appearance switch
        {
            CreatorAppearance.Light => CreatorAppearance.Light,
            CreatorAppearance.Dark => CreatorAppearance.Dark,
            CreatorAppearance.System => WindowsUsesLightTheme() ? CreatorAppearance.Light : CreatorAppearance.Dark,
            _ => CreatorAppearance.Default
        };
        if (appliedAppearance == appearance) return;

        if (appearance == CreatorAppearance.Default)
            anikiBrushes ??= new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/AnikiPackCreator;component/Themes/AnikiAppearance.xaml")
            };

        var colors = appearance == CreatorAppearance.Light ? LightColors : DarkColors;
        foreach (var key in LightColors.Keys)
        {
            if (!BaseBrushes.ContainsKey(key)) BaseBrushes.Add(key, (Brush)resources[key]);
            if (appearance == CreatorAppearance.Default)
            {
                resources[key] = anikiBrushes!.Contains(key)
                    ? anikiBrushes[key]
                    : BaseBrushes[key];
                continue;
            }
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[key])!);
            brush.Freeze();
            resources[key] = brush;
        }
        appliedAppearance = appearance;
        foreach (Window window in Application.Current.Windows)
        {
            if (window.WindowStyle != WindowStyle.None)
                Infrastructure.NativeWindowAppearance.Apply(window);
        }
    }

    private static bool WindowsUsesLightTheme() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 0) is 1;
}
