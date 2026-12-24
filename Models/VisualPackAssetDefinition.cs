using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Models;

public sealed class VisualPackAssetDefinition
{
    public VisualPackAssetDefinition(
        string fileName,
        string displayName,
        int width,
        int height,
        string description,
        string? previewOverlayResource = null,
        bool optional = false)
    {
        Optional = optional;
        FileName = fileName;
        DisplayName = displayName;
        Width = width;
        Height = height;
        Description = description;
        PreviewOverlayResource = previewOverlayResource;
    }

    // Internal only: the theme has a fallback, so a pack without this image stays valid. Not shown to the user.
    public bool Optional { get; }
    public string FileName { get; }
    public string DisplayName { get; }
    public int Width { get; }
    public int Height { get; }
    public string Description { get; }
    public string? PreviewOverlayResource { get; }

    // Exact older sizes Aniki Helper still installs: a restored pack keeps its original image untouched.
    public bool AcceptsSize(int width, int height) =>
        (width == Width && height == Height) ||
        (FileName.Equals("Login.jpg", StringComparison.OrdinalIgnoreCase) &&
         ((width == 550 && height == 200) || (width == 857 && height == 238)));

    public string DimensionText => $"{Width} × {Height}";

    // Order shown to the user: the pages as met in the theme, then menus and login
    public static IReadOnlyList<VisualPackAssetDefinition> All { get; } =
    [
        new(
            "Welcome.jpg",
            Loc.Get("AssetHubName"),
            1920,
            1080,
            Loc.Get("AssetHubDescription"),
            null),
        new("HomeProfileCard.jpg", Loc.Get("AssetHomeProfileCardName"), 1100, 300,
            Loc.Get("AssetHomeProfileCardDescription"), null, optional: true),
        new("MainBackground.jpg", Loc.Get("AssetMainName"), 1920, 1080, Loc.Get("AssetMainDescription")),
        new("GameOptionsView.jpg", Loc.Get("AssetGameOptionsName"), 1920, 1080,
            Loc.Get("AssetGameOptionsDescription"), null, optional: true),
        new(
            "StoreView.jpg",
            Loc.Get("AssetStoreName"),
            1920,
            1080,
            Loc.Get("AssetStoreDescription"),
            null),
        new(
            "FriendsView.jpg",
            Loc.Get("AssetFriendsName"),
            1920,
            1080,
            Loc.Get("AssetFriendsDescription"),
            null),
        new(
            "StatView.jpg",
            Loc.Get("AssetProfileName"),
            1920,
            1080,
            Loc.Get("AssetProfileDescription"),
            null),
        new(
            "AchievementsView.jpg",
            Loc.Get("AssetAchievementsName"),
            1920,
            1080,
            Loc.Get("AssetAchievementsDescription"),
            null),
        new(
            "MediaView.jpg",
            Loc.Get("AssetCapturesName"),
            1920,
            1080,
            Loc.Get("AssetCapturesDescription"),
            null),
        new("WebBrowserView.jpg", Loc.Get("AssetWebBrowserName"), 1920, 1080,
            Loc.Get("AssetWebBrowserDescription"), null, optional: true),
        new("NotificationView.jpg", Loc.Get("AssetNotificationsName"), 1920, 1080,
            Loc.Get("AssetNotificationsDescription"), null, optional: true),
        new("DownloadView.jpg", Loc.Get("AssetDownloadName"), 1920, 1080,
            Loc.Get("AssetDownloadDescription"), null, optional: true),
        new("FrameSettingsBackground.jpg", Loc.Get("AssetSettingsWindowName"), 1920, 1080, Loc.Get("AssetSettingsWindowDescription"),
            null),
        new("MainMenu.jpg", Loc.Get("AssetMainMenuName"), 531, 986, Loc.Get("AssetMainMenuDescription"),
            null),
        new("MessageBox.jpg", Loc.Get("AssetMessageBoxName"), 830, 429, Loc.Get("AssetMessageBoxDescription"),
            null),
        new(
            "Login.jpg",
            Loc.Get("AssetLoginName"),
            1180,
            370,
            Loc.Get("AssetLoginDescription"),
            null)
    ];
}
