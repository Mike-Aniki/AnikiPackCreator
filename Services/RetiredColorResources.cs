namespace AnikiVisualPackCreator.Services;

// These palette entries are no longer referenced by the current theme.
// Old projects may still contain overrides for them; ignore only this explicit list.
internal static class RetiredColorResources
{
    static readonly HashSet<string> Keys=new(StringComparer.Ordinal)
    {
        "BackgroundListNewsBrush",
        "BorderListNewsBrush",
        "CardNewsBackgroundBrush",
        "CardNewsBorderBrush",
        "FocusCardNewsBackgroundBrush",
        "AccentCardNewsBrush",
        "FocusBorderListNews",
        "FocusCardNewsBorder",
        "BackgroundListNews",
        "BorderListNews",
        "FocusBorderListNews_Left",
        "FocusBorderListNews_Right",
        "AccentCardNews",
        "CardNewsBackground",
        "CardNewsBorder",
        "FocusCardNewsBorder_Left",
        "FocusCardNewsBorder_Right",
        "FocusCardNewsBackground",
        // Removed from the built-in palettes (December 2026)
        "BackgroundAH",
        "BackgroundAHDark",
        "BackgroundAHBrush",
        "BackgroundAHDarkBrush",
        "FriendsCardBorderOffline",
        "FriendsCardBorderOfflineBrush",
        "FocusFriendsCardBackground",
        "FocusFriendsCardBackgroundBrush",
        "HubBannerBackgroundBrush",
        "HubCardBottomBackgroundBrush",
        "ShadeDetails_Stop0",
        "ShadeDetails_Stop1",
        "ShadeDetails_Stop2",
        "ShadeDetails_Stop3",
    };
    internal static bool Contains(string key)=>Keys.Contains(key);
    // Still exported because the pills of older palettes are derived from it, but no longer a setting:
    // the panels it painted follow BackgroundMenu now
    internal static bool IgnoresOverride(string key)=>Contains(key)||key=="OverlayMenu";
    internal static Dictionary<string,string> Filter(Dictionary<string,string>? values)=>
        values?.Where(pair=>!IgnoresOverride(pair.Key)).ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal) ?? new();
}
