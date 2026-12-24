// Same file as Aniki Helper (Services/ColorPacks/SemanticColorResources.cs): the previews apply the rules
// the theme applies when it loads a palette. Copy it again when the Helper changes. Never used by the export.
#nullable disable
using System.Windows;
using System.Windows.Media;

namespace AnikiHelper.Services.ColorPacks
{
    internal static class SemanticColorResources
    {
        // Fallbacks inside the palette
        internal static void AddLegacyFallbacks(ResourceDictionary resources)
        {
            if (resources == null) return;

            SpreadExpertHighlight(resources);
            AlignLightExpertPalette(resources);
            EnsureReadableText(resources);
            LightenDefaultBubble(resources);
            AddTopBarDim(resources);
            // Pills have their own colours since v4: older palettes keep the look they had
            AddAlias(resources, "AnikiPillBackgroundBrush", "OverlayMenu");
            AddAlias(resources, "AnikiPillTextBrush", "TextHighlightBrush");

            if (!resources.Contains("GameImageSourceTabActiveForeground"))
            {
                if (resources["ActiveButtonForegroundBrush"] is Brush activeForeground)
                    resources["GameImageSourceTabActiveForeground"] = activeForeground;
                else if (ReadableOnAccent(resources) is Brush readable)
                    resources["GameImageSourceTabActiveForeground"] = readable;
            }
            AddBrushFallback(resources, "GameImageSourceTabActiveForeground", "TextColorDark", "TextBrushDark");
            AddBrushFallback(resources, "ActiveButtonForegroundBrush", "TextColor", "TextBrush");

            if (!resources.Contains("Accent")) return;
            var accent = resources["AccentBrush"] as Brush;
            if (accent == null && resources["Accent"] is Color color)
                accent = new SolidColorBrush(color);
            if (accent == null) return;

            foreach (var key in new[]
            {
                "BadgeBackgroundBrush", "ActiveButtonBackgroundBrush",
                "OutgoingMessageBackgroundBrush", "SocialVoiceVolumeBrush",
                "SocialVoiceBorderBrush"
            })
            {
                if (!resources.Contains(key)) resources[key] = accent;
            }
        }

        // Expert packs that changed the highlight brush kept the old highlight in the Hub titles and the statistics
        private static void SpreadExpertHighlight(ResourceDictionary resources)
        {
            if (!(resources["TextHighlight"] is Color before) || !(Average(resources["TextHighlightBrush"]) is Color highlight) || highlight == before) return;
            // A title colour chosen by the author stays
            foreach (var key in new[] { "TextHubBannerCardTitle", "TextHubSuggestedGameBanner", "TextOnMediaHighlight" })
                if (resources[key] is Color own && own == before) resources[key] = highlight;
            var stats = new[] { "TextHighlightStatView", "TextHighlightNewsView", "TextHubPercentAchievement" };
            if (resources[stats[0]] is Color first && Equals(resources[stats[1]], first) && Equals(resources[stats[2]], first))
                foreach (var key in stats) resources[key] = highlight;
            // The template accent, never shown in the Creator, stayed in thin lines and a few icons
            if (resources["Accent"] is Color accent && Average(resources["AccentBrush"]) == null && resources.Contains("ActiveButtonBackgroundBrush"))
            {
                if (resources["GlassInnerLine_Mid"] is Color line && line == accent) resources["GlassInnerLine_Mid"] = highlight;
                resources["Accent"] = highlight;
            }
            resources["TextHighlight"] = highlight;
        }

        // The Creator writes this dark colour when the author did not choose one for the sent messages
        private static readonly Color DefaultBubble = Color.FromRgb(0x21, 0x24, 0x2A);

        // Dark text on a light page: the untouched dark bubble becomes the main colour, tinted with the highlight
        // to stay different from the received messages. A colour chosen by the author stays
        private static void LightenDefaultBubble(ResourceDictionary resources)
        {
            if (!(Average(resources["OutgoingMessageBackgroundBrush"]) is Color bubble) || bubble != DefaultBubble) return;
            var page = Average(resources["SecondaryViewBackground"]) ?? resources["SecondaryViewBackground_Center"] as Color?;
            var text = Average(resources["TextBrush"]) ?? resources["TextColor"] as Color?;
            if (page == null || text == null || Luminance(page.Value) <= 0.2 || Luminance(text.Value) > 0.2) return;

            var card = resources["OverlayMenu_Mid"] is Color main && IsLight(main) ? main : Colors.White;
            var tint = Average(resources["TextHighlightBrush"]) ?? resources["TextHighlight"] as Color? ?? card;
            var brush = new SolidColorBrush(Color.FromRgb(Mix(card.R, tint.R, 0.2), Mix(card.G, tint.G, 0.2), Mix(card.B, tint.B, 0.2)));
            brush.Freeze();
            resources["OutgoingMessageBackgroundBrush"] = brush;
        }

        // Expert packs edit the brushes and leave the base colours of the dark template: with a light page and dark text,
        // everything built on these colours (fields, lines, icons, artwork shades) would still be painted for a dark theme
        private static void AlignLightExpertPalette(ResourceDictionary resources)
        {
            if (!(resources["SecondaryViewBackground_Center"] is Color basePage) || Luminance(basePage) > 0.2) return;
            if (!(Average(resources["SecondaryViewBackground"]) is Color page) || Luminance(page) <= 0.4) return;
            if (!(Average(resources["TextBrush"]) is Color text) || Luminance(text) > 0.2 || Contrast(text, page) < 3) return;

            Color ReadBrush(string key, Color fallback) => Average(resources[key]) ?? fallback;
            // Only a text readable on the page can stand in for the light one
            Color ReadText(string key) { var own = ReadBrush(key, text); return Contrast(own, page) >= 3 ? own : text; }
            var secondary = ReadText("TextAltBrush");
            var detail = ReadText("TextDetailBrush");
            var highlight = ReadText("TextHighlightBrush");
            var menu = ReadBrush("BackgroundMenu", page);
            var card = resources["OverlayMenu_Mid"] is Color main && Luminance(main) > 0.4 ? main : menu;
            card.A = 255;

            var keys = new System.Collections.Generic.List<string>();
            foreach (var key in resources.Keys)
                if (key is string name && resources[name] is Color) keys.Add(name);

            foreach (var key in keys)
            {
                var color = (Color)resources[key];
                var light = Luminance(color);
                if (key == "TextColorDark" || StartsWithAny(key, "GameFocus", "CoverFlash", "Glass", "ShadeBottom_", "ShadeBackground_", "Progress", "Status")) continue;

                if (key.StartsWith("Text", System.StringComparison.Ordinal) || key.Contains("TextColor") || key.StartsWith("ButtonIconColor", System.StringComparison.Ordinal))
                {
                    if (light <= Luminance(page) && Contrast(color, page) >= 3) continue;
                    resources[key] = key.Contains("Highlight") || key.Contains("Percent") || key.Contains("BannerCardTitle") || key.Contains("SuggestedGameBanner") ? highlight
                        : key.Contains("AltDetail") ? text
                        : key.Contains("Detail") || key.Contains("Date") ? detail
                        : key.Contains("Secondary") || key.Contains("GameAchievement") || key.EndsWith("Desc", System.StringComparison.Ordinal) ? secondary
                        : text;
                }
                else if (key.Contains("Separator") || key.Contains("Border"))
                {
                    // Pale lines vanish on a light page
                    if (light > 0.6 && color.A > 0) resources[key] = Color.FromArgb(color.A, text.R, text.G, text.B);
                }
                else if (light < 0.2 && color.A > 0 && (key.Contains("Background") || key.Contains("Bar_") || key.Contains("Card") || key.Contains("Shade")
                    || StartsWithAny(key, "OverlayMenu_", "MenuHeader_", "ButtonPlay_", "ButtonDetails_", "ColorBottomBar", "HubCardMask")))
                {
                    var surface = StartsWithAny(key, "SecondaryViewBackground", "Shade") ? page
                        : key.StartsWith("Menu", System.StringComparison.Ordinal) ? menu
                        : key.StartsWith("TopBar_", System.StringComparison.Ordinal) ? ReadBrush("TopBar", card)
                        : key.StartsWith("BottomBar_", System.StringComparison.Ordinal) ? ReadBrush("BottomBar", card)
                        : key == "OverlayMenu_Bottom" ? Darker(card, 0.05)
                        : card;
                    resources[key] = Color.FromArgb(color.A, surface.R, surface.G, surface.B);
                }
            }
        }

        private static bool StartsWithAny(string key, params string[] starts)
        {
            foreach (var start in starts)
                if (key.StartsWith(start, System.StringComparison.Ordinal)) return true;
            return false;
        }

        internal static Color Darker(Color color, double amount) => Color.FromArgb(color.A,
            Mix(color.R, 0, amount), Mix(color.G, 0, amount), Mix(color.B, 0, amount));

        internal static bool IsLight(Color color) => Luminance(color) > 0.5;

        // Opaque colour of a brush. A brush that points to a base colour has none: read here,
        // it would give the colour of the palette in use, not of the one being loaded
        private static Color? Average(object value)
        {
            if (value is SolidColorBrush solid) return !(solid.ReadLocalValue(SolidColorBrush.ColorProperty) is Color) ? (Color?)null : solid.Color.A >= 0xCC ? solid.Color : (Color?)null;
            if (!(value is GradientBrush gradient) || gradient.GradientStops.Count == 0) return null;
            int r = 0, g = 0, b = 0, count = gradient.GradientStops.Count;
            foreach (var stop in gradient.GradientStops)
            {
                if (!(stop.ReadLocalValue(GradientStop.ColorProperty) is Color) || stop.Color.A < 0xCC) return null;
                r += stop.Color.R; g += stop.Color.G; b += stop.Color.B;
            }
            return Color.FromRgb((byte)(r / count), (byte)(g / count), (byte)(b / count));
        }

        private static readonly string[] GuardedTextKeys =
        {
            "TextColor", "TextSecondaryColor", "TextDetail", "TextAltDetail", "TextHighlight"
        };

        // Main text colours pushed to 4.5:1 on the page background; text meant for another surface (below 2:1) is left alone
        private static void EnsureReadableText(ResourceDictionary resources)
        {
            if (!(resources["SecondaryViewBackground_Center"] is Color center) ||
                !(resources["SecondaryViewBackground_Mid"] is Color mid) ||
                center.A < 0xCC || mid.A < 0xCC) return;

            foreach (var key in GuardedTextKeys)
            {
                if (!(resources[key] is Color text)) continue;
                var readable = ReadableOnPage(text, center, mid);
                if (readable != text) resources[key] = readable;
            }
        }

        // Text pushed toward white or black until 4.5:1 on both page colors; below 2:1 it is meant for another surface
        internal static Color ReadableOnPage(Color text, Color center, Color mid)
        {
            var surfaces = new[] { center, mid };
            var current = WorstContrast(text, surfaces);
            if (current >= 4.5 || current < 2.0) return text;

            var target = Luminance(Over(text, center)) < Luminance(center) ? Colors.Black : Colors.White;
            for (var step = 1; step <= 50; step++)
            {
                var t = step / 50.0;
                var candidate = Color.FromArgb(Mix(text.A, 255, t), Mix(text.R, target.R, t),
                    Mix(text.G, target.G, t), Mix(text.B, target.B, t));
                if (WorstContrast(candidate, surfaces) >= 4.5) return candidate;
            }
            return text;
        }

        // Veil over the page while the top bar has the focus: dark on dark palettes, page colour on light ones
        private static void AddTopBarDim(ResourceDictionary resources)
        {
            // Palettes only: other option files would cover the palette value with black
            if (!(resources["SecondaryViewBackground_Center"] is Color page)) return;
            if (!resources.Contains("TopBarDimBrush"))
            {
                var veil = page.A >= 0xCC && Luminance(page) > 0.4
                    ? Color.FromArgb(0x8C, page.R, page.G, page.B)
                    : Color.FromArgb(0x66, 0, 0, 0);
                var brush = new SolidColorBrush(veil);
                brush.Freeze();
                resources["TopBarDimBrush"] = brush;
            }
            // Text over artwork and video: the palette text; light palettes shade the artwork in the page colour
            var lightPage = page.A >= 0xCC && Luminance(page) > 0.4;
            foreach (var role in new[]
            {
                new[] { "TextOnMedia", "TextColor" }, new[] { "TextOnMediaDetail", "TextDetail" },
                new[] { "TextOnMediaHighlight", "TextHighlight" }, new[] { "TextOnMediaSecondary", "TextSecondaryColor" },
                new[] { "TextOnMediaAltDetail", "TextAltDetail" }, new[] { "TextOnMediaIcon", "ButtonIconColorDark" }
            })
            {
                if (!resources.Contains(role[0]) && resources[role[1]] is Color own) resources[role[0]] = own;
                if (!resources.Contains(role[0] + "Brush") && resources[role[0]] is Color color)
                {
                    var mediaBrush = new SolidColorBrush(color);
                    mediaBrush.Freeze();
                    resources[role[0] + "Brush"] = mediaBrush;
                }
            }
            AddArtworkTexts(resources, lightPage);
            // Profile card of the Hub: light text on its dark shades, the page text on the light ones
            if (!resources.Contains("HubProfileText") && resources[lightPage ? "TextColor" : "TextLogin"] is Color profileText)
                resources["HubProfileText"] = profileText;
            if (!lightPage) AddHubCardTexts(resources);
            if (lightPage) AddLightProfileCard(resources, page);
            if (lightPage)
            {
                foreach (var shade in new[] { "MediaShadeBrush", "MediaShadeDeepBrush", "HubNoticeCardBrush" })
                {
                    if (resources.Contains(shade)) continue;
                    var shadeBrush = new SolidColorBrush(Color.FromArgb(shade == "HubNoticeCardBrush" ? (byte)0xCC : (byte)0xFF, page.R, page.G, page.B));
                    shadeBrush.Freeze();
                    resources[shade] = shadeBrush;
                }
                // Hub game and media cards stay dark over their artwork: light text on them
                foreach (var cardText in new[] { new { Key = "HubCardTitleBrush", Color = Color.FromRgb(0xFF, 0xFF, 0xFF) }, new { Key = "HubCardTextBrush", Color = Color.FromRgb(0xEA, 0xEA, 0xEA) } })
                {
                    if (resources.Contains(cardText.Key)) continue;
                    var cardTextBrush = new SolidColorBrush(cardText.Color);
                    cardTextBrush.Freeze();
                    resources[cardText.Key] = cardTextBrush;
                }
                // Small accent titles on the same cards: the highlight, lightened until it reads on the dark artwork
                if (!resources.Contains("HubCardLabelBrush") && resources["TextHighlight"] is Color accentText)
                {
                    var label = LightenOnArtwork(accentText);
                    var labelBrush = new SolidColorBrush(label);
                    labelBrush.Freeze();
                    resources["HubCardLabelBrush"] = labelBrush;
                }
                AddHubEditPanels(resources, page);
                // Extra shade for the texts laid on a picture without enough veil (Store tabs, Top 3 of the profile)
                if (!resources.Contains("LightPageShadeBrush"))
                {
                    var pageShade = new SolidColorBrush(Color.FromRgb(page.R, page.G, page.B));
                    pageShade.Freeze();
                    resources["LightPageShadeBrush"] = pageShade;
                }
                // The orange of low disks and batteries, darkened until it reads on a light card
                if (!resources.Contains("AnikiBatteryLowTextBrush") && resources["OverlayMenu_Mid"] is Color lowCard && Luminance(lowCard) > 0.4)
                {
                    var orange = resources["StatusAwayColor"] is Color away ? away : Color.FromRgb(0xFF, 0x98, 0x00);
                    var low = orange;
                    for (var step = 1; step <= 20 && Contrast(low, lowCard) < 4.5; step++) low = Darker(orange, step / 20.0);
                    var lowBrush = new SolidColorBrush(low);
                    lowBrush.Freeze();
                    resources["AnikiBatteryLowTextBrush"] = lowBrush;
                }
                // Status colours written as text: same hue, darkened on a light card
                if (resources["OverlayMenu_Mid"] is Color statusCard && Luminance(statusCard) > 0.4)
                    foreach (var status in new[] { "Online", "Away", "Busy" })
                    {
                        var statusKey = "Status" + status + "TextBrush";
                        if (resources.Contains(statusKey)) continue;
                        var bright = resources["Status" + status + "Color"] is Color own ? own
                            : status == "Online" ? Color.FromRgb(0x4C, 0xD9, 0x64)
                            : status == "Away" ? Color.FromRgb(0xFF, 0x98, 0x00)
                            : Color.FromRgb(0xB0, 0x00, 0x20);
                        var text = bright;
                        for (var step = 1; step <= 20 && Contrast(text, statusCard) < 4.5; step++) text = Darker(bright, step / 20.0);
                        var statusBrush = new SolidColorBrush(text);
                        statusBrush.Freeze();
                        resources[statusKey] = statusBrush;
                    }
                // Quit in the in-game overlay: same red, darkened on a light card
                if (!resources.Contains("OverlayQuitBrush") && resources["OverlayMenu_Mid"] is Color quitCard && Luminance(quitCard) > 0.4)
                {
                    var red = Color.FromRgb(0xFF, 0x3B, 0x3B);
                    var quit = red;
                    for (var step = 1; step <= 20 && Contrast(quit, quitCard) < 4.5; step++) quit = Darker(red, step / 20.0);
                    var quitBrush = new SolidColorBrush(quit);
                    quitBrush.Freeze();
                    resources["OverlayQuitBrush"] = quitBrush;
                }
            }
            // White theme icons in the text colour on light palettes
            if (lightPage && !resources.Contains("ThemeIconTintBrush") && resources["TextColor"] is Color iconTint)
            {
                var iconBrush = new SolidColorBrush(iconTint);
                iconBrush.Freeze();
                resources["ThemeIconTintBrush"] = iconBrush;
            }
            // Tint from the palette itself; the Constants brush only sees the Constants colour
            if (!resources.Contains("CinematicOverlayTintBrush") && resources["ControlBackgroundColor"] is Color tint)
            {
                var tintBrush = new SolidColorBrush(tint);
                tintBrush.Freeze();
                resources["CinematicOverlayTintBrush"] = tintBrush;
            }
        }

        private static readonly Color ArtworkVeil = Color.FromRgb(0x20, 0x20, 0x20);

        // A colour lightened until it reads on the dark shade of a picture
        internal static Color LightenOnArtwork(Color color)
        {
            var label = Color.FromRgb(color.R, color.G, color.B);
            for (var step = 1; step <= 20 && Contrast(label, ArtworkVeil) < 6; step++)
                label = Color.FromRgb(Mix(color.R, 255, step / 20.0), Mix(color.G, 255, step / 20.0), Mix(color.B, 255, step / 20.0));
            return label;
        }

        // Dark palettes: the texts of the Hub picture cards in the palette colours.
        // The brushes of Constants only see the default colours, the titles stayed gold with every palette
        private static void AddHubCardTexts(ResourceDictionary resources)
        {
            foreach (var role in new[]
            {
                new { Key = "HubCardTitleBrush", Source = "TextHubBannerCardTitle" },
                new { Key = "HubCardTextBrush", Source = "TextHubBannerCardBottom" },
                new { Key = "HubCardLabelBrush", Source = "TextHighlight" }
            })
            {
                if (resources.Contains(role.Key)) continue;
                if (!((Average(resources[role.Source + "Brush"]) ?? resources[role.Source] as Color?) is Color color)) continue;
                var brush = new SolidColorBrush(LightenOnArtwork(color));
                brush.Freeze();
                resources[role.Key] = brush;
            }
        }

        // Texts on picture cards, always over a dark shade: the palette colours, made light on light palettes
        private static void AddArtworkTexts(ResourceDictionary resources, bool lightPage)
        {
            // Vivid pages can have dark texts without being light
            if (resources["TextColor"] is Color main && Contrast(Over(main, ArtworkVeil), ArtworkVeil) < 3) lightPage = true;
            foreach (var role in new[]
            {
                new { Key = "OnArtwork", Source = "TextColor", Brush = "TextBrush", Light = Colors.White },
                new { Key = "OnArtworkDetail", Source = "TextDetail", Brush = "TextDetailBrush", Light = Color.FromRgb(0xD6, 0xD6, 0xD6) },
                new { Key = "OnArtworkSecondary", Source = "TextSecondaryColor", Brush = "TextAltBrush", Light = Color.FromRgb(0xEA, 0xEA, 0xEA) },
                new { Key = "OnArtworkAltDetail", Source = "TextAltDetail", Brush = "TextDetailAltBrush", Light = Color.FromRgb(0xD6, 0xD6, 0xD6) },
                new { Key = "OnArtworkIcon", Source = "ButtonIconColorDark", Brush = "ButtonIconDarkBrush", Light = Colors.White },
                new { Key = "OnArtworkHighlight", Source = "TextHighlight", Brush = "TextHighlightBrush", Light = Colors.White }
            })
            {
                if (!resources.Contains(role.Key))
                {
                    if (!((Average(resources[role.Brush]) ?? resources[role.Source] as Color?) is Color color)) continue;
                    if (lightPage && Contrast(Over(color, ArtworkVeil), ArtworkVeil) < 4.5)
                        color = role.Key == "OnArtworkHighlight" ? LightenOnArtwork(color) : role.Light;
                    resources[role.Key] = color;
                }
                if (resources.Contains(role.Key + "Brush") || !(resources[role.Key] is Color own)) continue;
                var brush = new SolidColorBrush(own);
                brush.Freeze();
                resources[role.Key + "Brush"] = brush;
            }
            if (resources.Contains("ArtworkCardBaseBrush")) return;
            var card = lightPage ? Color.FromRgb(0x14, 0x16, 0x1A) : resources["OverlayMenu_Mid"] as Color?;
            if (card == null) return;
            var cardBrush = new SolidColorBrush(card.Value);
            cardBrush.Freeze();
            resources["ArtworkCardBaseBrush"] = cardBrush;
        }

        // Profile card of the Hub on light palettes: no dark shade, light glass, lines in the text colour
        private static void AddLightProfileCard(ResourceDictionary resources, Color page)
        {
            void Set(string key, Color color)
            {
                if (resources.Contains(key)) return;
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                resources[key] = brush;
            }
            var ink = resources["TextColor"] is Color text ? text : Colors.Black;
            var surface = resources["OverlayMenu_Mid"] is Color menu && Luminance(menu) > 0.4 ? menu : page;
            if (!resources.Contains("HubProfileDarkShadeOpacity")) resources["HubProfileDarkShadeOpacity"] = 0.0;
            // The brush of Constants only sees the default colour: the card stayed black
            Set("HubProfileCardScrimBrush", resources["HubProfileCardScrim"] is Color scrim && Luminance(scrim) > 0.4
                ? scrim : Color.FromArgb(0xB8, page.R, page.G, page.B));
            foreach (var level in new[] { "32", "3A", "42", "48", "4E", "54", "5A", "61", "72", "75" })
                Set("HubProfileGlass" + level + "Brush", Color.FromArgb(0x99, surface.R, surface.G, surface.B));
            foreach (var level in new[] { "22", "28", "32", "45", "55", "66" })
                Set("HubProfileLine" + level + "Brush", Color.FromArgb(System.Convert.ToByte(level, 16), ink.R, ink.G, ink.B));
            foreach (var gold in new[]
            {
                new { Key = "HubProfileGoldSoftBrush", Color = Color.FromRgb(0xFF, 0xD4, 0x93) },
                new { Key = "HubProfileGoldVividBrush", Color = Color.FromRgb(0xFF, 0xD4, 0x37) },
                new { Key = "HubProfileGoldBrush", Color = Color.FromRgb(0xE8, 0xB8, 0x5B) }
            })
            {
                var readable = gold.Color;
                for (var step = 1; step <= 20 && Contrast(readable, page) < 4.8; step++) readable = Darker(gold.Color, step / 20.0);
                Set(gold.Key, readable);
            }
            Set("HubProfileGoldTintBrush", Color.FromArgb(0x33, 0xE8, 0xB8, 0x5B));
        }

        // Hub Edit Mode panels on light palettes: the menu surface, lines and fills in the text colour
        private static void AddHubEditPanels(ResourceDictionary resources, Color page)
        {
            var surface = resources["OverlayMenu_Mid"] is Color menu && menu.A >= 0xCC ? menu : page;
            var ink = resources["TextColor"] is Color text ? text : Colors.Black;
            Color Tint(double amount, byte alpha) => Color.FromArgb(alpha,
                Mix(surface.R, ink.R, amount), Mix(surface.G, ink.G, amount), Mix(surface.B, ink.B, amount));
            Color Ink(byte alpha) => Color.FromArgb(alpha, ink.R, ink.G, ink.B);

            foreach (var entry in new[]
            {
                new { Key = "HubEditPanelBrush", Color = Tint(0, 0xF2) },
                new { Key = "HubEditPanelLineBrush", Color = Ink(0x38) },
                new { Key = "HubEditRowBrush", Color = Ink(0x0A) },
                new { Key = "HubEditRowLineBrush", Color = Ink(0x26) },
                new { Key = "HubEditOptionLineBrush", Color = Ink(0x18) },
                new { Key = "HubEditRowSelectedBrush", Color = Ink(0x14) },
                new { Key = "HubEditChipBrush", Color = Tint(0.04, 0xF2) },
                new { Key = "HubEditChipOffBrush", Color = Tint(0.02, 0xD0) },
                new { Key = "HubEditChipCurrentBrush", Color = Tint(0.10, 0xF8) },
                new { Key = "HubEditChipMoveBrush", Color = Tint(0.16, 0xFA) },
                new { Key = "HubEditChipDimBrush", Color = Tint(0, 0x8C) },
                new { Key = "HubEditChipLabelBrush", Color = Tint(0, 0xEE) }
            })
            {
                if (resources.Contains(entry.Key)) continue;
                var brush = new SolidColorBrush(entry.Color);
                brush.Freeze();
                resources[entry.Key] = brush;
            }
        }

        private static double WorstContrast(Color text, Color[] surfaces)
        {
            var worst = double.MaxValue;
            foreach (var surface in surfaces)
                worst = System.Math.Min(worst, Contrast(Over(text, surface), surface));
            return worst;
        }

        // Translucent text as seen on an opaque surface
        private static Color Over(Color top, Color under)
        {
            var a = top.A / 255.0;
            return Color.FromRgb(Mix(under.R, top.R, a), Mix(under.G, top.G, a), Mix(under.B, top.B, a));
        }

        private static byte Mix(byte from, byte to, double t) =>
            (byte)System.Math.Round(from + (to - from) * t);

        // Text on the accent fill: the palette's dark text when readable, else the most readable of light text, black, white
        private static Brush ReadableOnAccent(ResourceDictionary resources)
        {
            var accent = ColorOf(resources, "Accent", "AccentBrush");
            if (accent == null) return null;
            var dark = ColorOf(resources, "TextColorDark", "TextBrushDark");
            Color best;
            if (dark.HasValue && Contrast(accent.Value, dark.Value) >= 4.5)
            {
                best = dark.Value;
            }
            else
            {
                var candidates = new System.Collections.Generic.List<Color> { Colors.Black, Colors.White };
                if (dark.HasValue) candidates.Insert(0, dark.Value);
                var light = ColorOf(resources, "TextColor", "TextBrush");
                if (light.HasValue) candidates.Insert(0, light.Value);
                best = candidates[0];
                foreach (var candidate in candidates)
                    if (Contrast(accent.Value, candidate) > Contrast(accent.Value, best) + 0.01) best = candidate;
            }
            var brush = new SolidColorBrush(best);
            brush.Freeze();
            return brush;
        }

        private static Color? ColorOf(ResourceDictionary resources, string colorKey, string brushKey)
        {
            if (resources[colorKey] is Color color) return color;
            if (resources[brushKey] is SolidColorBrush brush) return brush.Color;
            return null;
        }

        private static double Contrast(Color a, Color b)
        {
            var la = Luminance(a); var lb = Luminance(b);
            return (System.Math.Max(la, lb) + 0.05) / (System.Math.Min(la, lb) + 0.05);
        }

        private static double Luminance(Color c)
        {
            double Channel(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : System.Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }

        private static void AddAlias(ResourceDictionary resources, string key, string source)
        {
            if (!resources.Contains(key) && resources[source] is Brush brush) resources[key] = brush;
        }

        private static void AddBrushFallback(ResourceDictionary resources, string key, string colorKey, string brushKey)
        {
            if (resources.Contains(key)) return;

            if (resources[colorKey] is Color color)
                resources[key] = new SolidColorBrush(color);
            else if (resources[brushKey] is Brush brush)
                resources[key] = brush;
        }
    }
}
