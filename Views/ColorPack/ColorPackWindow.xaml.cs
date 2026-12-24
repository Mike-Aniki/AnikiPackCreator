using AnikiVisualPackCreator.Models;
using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using Microsoft.Win32;
using System.Diagnostics;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Markup;
using System.Xml.Linq;

using ThemePalette = AnikiHelper.Services.ColorPacks.SemanticColorResources;
namespace AnikiVisualPackCreator;

public partial class ColorPackWindow : UserControl, INotifyPropertyChanged
{
    private string badges = ColorPackPalette.Start.Badges;
    private string activeButtons = ColorPackPalette.Start.ActiveButtons;
    private string activeButtonText = string.Empty;
    private string outgoingMessages = ColorPackPalette.Start.OutgoingMessages;
    private Dictionary<string, string> expertOverrides = new();
    private string? previousAutomaticXaml;
    private readonly Stack<PaletteSnapshot> paletteUndo = new();
    private readonly Stack<PaletteSnapshot> paletteRedo = new();
    private bool restoringPalette;
    private bool comparingPalette;
    private bool exportStep;
    private double pickerHue, pickerSaturation, pickerValue;
    private string? pickerSyncedKey;
    private string? pickerGestureKey;
    private string? pickerDraftHex;
    private readonly System.Windows.Threading.DispatcherTimer pickerTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(85)
    };
    private sealed record PaletteSnapshot(Dictionary<string, string> Colors, Dictionary<string, string> Overrides, HashSet<string> Automatic, Dictionary<string, string> Extras);
    private HashSet<string> automaticColors = new(AutomaticPalette.Keys);
    // Optional colours: only the ones chosen by hand, and what the palette gives them otherwise
    private Dictionary<string, string> extraColors = new();
    private Dictionary<string, string> extraDefaults = new();
    // Colours listed in the simple mode
    private static readonly HashSet<string> MainRows = new() { "Background", "Cards", "Menus", "PrimaryText", "SecondaryText", "HighlightText", "Focus", "ActiveButtons", "ActiveButtonText", "PillBackground", "PillText", "PanelBorder", "TopBar" };
    private static bool CanBeAutomatic(string key) => AutomaticPalette.Supports(key) || ExtraPaletteColors.Contains(key);
    private bool IsAutomatic(string key) => ExtraPaletteColors.Contains(key) ? !extraColors.ContainsKey(key) : automaticColors.Contains(key);
    private static readonly string[] PaletteKeys = { "Badges", "ActiveButtons", "ActiveButtonText", "OutgoingMessages", "PrimaryAccent", "SecondaryAccent", "Focus", "ActionButtons", "Progress", "Background", "Bars", "Menus", "CinematicOverlay", "MenuHeader", "Cards", "Border", "Notifications", "PrimaryText", "SecondaryText", "HighlightText" };
    private HashSet<string> lastSimpleChanges = new();
    private string primaryAccent = ColorPackPalette.Start.PrimaryAccent;
    private string secondaryAccent = ColorPackPalette.Start.SecondaryAccent;
    private string focusColor = ColorPackPalette.Start.Focus;
    private string actionButtonsColor = ColorPackPalette.Start.ActionButtons;
    private string progressColor = ColorPackPalette.Start.Progress;

    private string backgroundColor = ColorPackPalette.Start.Background;
    private string barsColor = ColorPackPalette.Start.Bars;
    private string menusColor = ColorPackPalette.Start.Menus;
    private string cinematicOverlayColor = ColorPackPalette.Start.CinematicOverlay;
    private string menuHeaderColor = ColorPackPalette.Start.MenuHeader;
    private string cardsColor = ColorPackPalette.Start.Cards;
    private string borderColor = ColorPackPalette.Start.Border;
    private string notificationsColor = ColorPackPalette.Start.Notifications;
    private string primaryText = ColorPackPalette.Start.PrimaryText;
    private string secondaryText = ColorPackPalette.Start.SecondaryText;
    private string highlightText = ColorPackPalette.Start.HighlightText;
    private string statusText = Loc.Get("ColorStatusReady");
    private string? currentProjectPath;
    private string? communityPreviewPath;
    private string currentPackId = string.Empty;
    private bool suppressDirtyState = true;
    private bool isDirty;
    private string selectedPreviewFamilyKey = "Background";

    private Brush previewBackgroundBrush = Brushes.Black;
    private Brush previewSurfaceBrush = Brushes.Black;
    private Brush previewTopBarBrush = Brushes.Black;
    private Brush previewBottomBarBrush = Brushes.Black;
    private Brush previewFocusBrush = Brushes.Gold;
    private Brush previewPlayBrush = Brushes.Black;
    private Brush previewTextBrush = Brushes.White;
    private Brush previewSecondaryTextBrush = Brushes.LightGray;
    private Brush previewHighlightTextBrush = Brushes.Gold;
    private Brush previewBorderBrush = Brushes.Gray;
    private Brush previewAccentBrush = Brushes.Gold;
    private Brush previewProgressBackgroundBrush = Brushes.Black;
    private Brush previewNotificationBrush = Brushes.Black;
    private Brush previewNotificationBorderBrush = Brushes.Gold;

    public ColorPackWindow() : this(false) { }

    internal ColorPackWindow(bool detailedPreviews)
    {
        this.detailedPreviews=detailedPreviews;
        InitializeComponent();
        if (!detailedPreviews)
        {
            AdaptivePackLayout.Attach(this, WorkspaceScroll, ProjectSteps, ProjectNameLabel, ExportPreviewPanel, compact =>
            {
                PalettePanel.Height = compact ? 320 : double.NaN;
                PreviewResourceHost.Height = compact ? 290 : double.NaN;
                AdaptivePackLayout.PlaceBelow(PreviewActions, compact, 1, 2);
                PreviewActions.Margin = compact ? new Thickness(0, 8, 0, 0) : new Thickness(10, 0, 0, 0);
            },
            (ContentWorkspace, [PalettePanel, ColorPreviewPanel, PickerPanel]),
            (ExportWorkspace, [ExportMainPanel, ExportSidebar]));
        }
        pickerTimer.Tick += (_, _) => RenderPickerDraft();
        if (detailedPreviews)
        {
            PickerPanel.Visibility = Visibility.Collapsed;
            PickerColumn.Width = new GridLength(0);
            PickerGap.Width = new GridLength(0);
        }
        InstallCurrentColorScenes();
        DataContext = this;
        UpdateAutomaticColors();
        RefreshPreview();
        SelectPreviewFamily("Background", switchScene: false);
        suppressDirtyState = false;
        isDirty = false;
        Loaded += (_, _) => { RefreshCommunityPreviewUi(); RefreshPackIdUi(); NotifyUi(); };
        ShowStep(false);
        if (detailedPreviews)
        {
            UsePreviewAsCoverButton.Visibility = Visibility.Collapsed;
            PreviewResourceHost.Width = 960;
            PreviewResourceHost.Height = 540;
            PreviewResourceHost.Margin = new Thickness(0);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Badges
    {
        get => badges;
        set => SetPaletteValue(ref badges, value, nameof(Badges), nameof(BadgesBrush));
    }

    public string ActiveButtons
    {
        get => activeButtons;
        set => SetPaletteValue(ref activeButtons, value, nameof(ActiveButtons), nameof(ActiveButtonsBrush));
    }

    public string ActiveButtonText
    {
        get => activeButtonText;
        set => SetPaletteValue(ref activeButtonText, value, nameof(ActiveButtonText), nameof(ActiveButtonTextBrush));
    }

    public string OutgoingMessages
    {
        get => outgoingMessages;
        set => SetPaletteValue(ref outgoingMessages, value, nameof(OutgoingMessages), nameof(OutgoingMessagesBrush));
    }

    public string PrimaryAccent
    {
        get => primaryAccent;
        set => SetPaletteValue(ref primaryAccent, value, nameof(PrimaryAccent), nameof(PrimaryAccentBrush));
    }

    public string SecondaryAccent
    {
        get => secondaryAccent;
        set => SetPaletteValue(ref secondaryAccent, value, nameof(SecondaryAccent), nameof(SecondaryAccentBrush));
    }

    public string FocusColor
    {
        get => focusColor;
        set => SetPaletteValue(ref focusColor, value, nameof(FocusColor), nameof(FocusColorBrush));
    }

    public string ActionButtonsColor
    {
        get => actionButtonsColor;
        set => SetPaletteValue(ref actionButtonsColor, value, nameof(ActionButtonsColor), nameof(ActionButtonsColorBrush));
    }

    public string ProgressColor
    {
        get => progressColor;
        set => SetPaletteValue(ref progressColor, value, nameof(ProgressColor), nameof(ProgressColorBrush));
    }

    public string BackgroundColor
    {
        get => backgroundColor;
        set => SetPaletteValue(ref backgroundColor, value, nameof(BackgroundColor), nameof(BackgroundBrush));
    }

    public string BarsColor
    {
        get => barsColor;
        set => SetPaletteValue(ref barsColor, value, nameof(BarsColor), nameof(BarsColorBrush));
    }

    public string MenusColor
    {
        get => menusColor;
        set => SetPaletteValue(ref menusColor, value, nameof(MenusColor), nameof(MenusColorBrush));
    }

    public string CinematicOverlayColor
    {
        get => cinematicOverlayColor;
        set => SetPaletteValue(ref cinematicOverlayColor, value, nameof(CinematicOverlayColor), nameof(CinematicOverlayColorBrush));
    }

    public string MenuHeaderColor
    {
        get => menuHeaderColor;
        set => SetPaletteValue(ref menuHeaderColor, value, nameof(MenuHeaderColor), nameof(MenuHeaderColorBrush));
    }

    public string CardsColor
    {
        get => cardsColor;
        set => SetPaletteValue(ref cardsColor, value, nameof(CardsColor), nameof(CardsColorBrush));
    }

    public string BorderColor
    {
        get => borderColor;
        set => SetPaletteValue(ref borderColor, value, nameof(BorderColor), nameof(BorderColorBrush));
    }

    public string NotificationsColor
    {
        get => notificationsColor;
        set => SetPaletteValue(ref notificationsColor, value, nameof(NotificationsColor), nameof(NotificationsColorBrush));
    }

    public string PrimaryText
    {
        get => primaryText;
        set => SetPaletteValue(ref primaryText, value, nameof(PrimaryText), nameof(PrimaryTextBrush));
    }

    public string SecondaryText
    {
        get => secondaryText;
        set => SetPaletteValue(ref secondaryText, value, nameof(SecondaryText), nameof(SecondaryTextBrush));
    }

    public string HighlightText
    {
        get => highlightText;
        set => SetPaletteValue(ref highlightText, value, nameof(HighlightText), nameof(HighlightTextBrush));
    }

    public Brush BadgesBrush => BrushFromMaster(Badges, "#21242A");
    public Brush ActiveButtonsBrush => BrushFromMaster(ActiveButtons, "#21242A");
    public Brush ActiveButtonTextBrush => BrushFromMaster(ActiveButtonText, GetDefaultColor("ActiveButtonText"));
    public Brush OutgoingMessagesBrush => BrushFromMaster(OutgoingMessages, "#21242A");
    public Brush PrimaryAccentBrush => BrushFromMaster(PrimaryAccent, ColorPackPalette.DefaultPrimaryAccent);
    public Brush SecondaryAccentBrush => BrushFromMaster(SecondaryAccent, ColorPackPalette.DefaultSecondaryAccent);
    public Brush FocusColorBrush => BrushFromMaster(FocusColor, ColorPackPalette.DefaultFocus);
    public Brush ActionButtonsColorBrush => BrushFromMaster(ActionButtonsColor, ColorPackPalette.DefaultActionButtons);
    public Brush ProgressColorBrush => BrushFromMaster(ProgressColor, ColorPackPalette.DefaultProgress);

    public Brush BackgroundBrush => BrushFromMaster(BackgroundColor, ColorPackPalette.DefaultBackground);
    public Brush BarsColorBrush => BrushFromMaster(BarsColor, ColorPackPalette.DefaultBars);
    public Brush MenusColorBrush => BrushFromMaster(MenusColor, ColorPackPalette.DefaultMenus);
    public Brush CinematicOverlayColorBrush => BrushFromMaster(CinematicOverlayColor, ColorPackPalette.DefaultCinematicOverlay);
    public Brush MenuHeaderColorBrush => BrushFromMaster(MenuHeaderColor, ColorPackPalette.DefaultMenuHeader);
    public Brush CardsColorBrush => BrushFromMaster(CardsColor, ColorPackPalette.DefaultCards);
    public Brush BorderColorBrush => BrushFromMaster(BorderColor, ColorPackPalette.DefaultBorder);
    public Brush NotificationsColorBrush => BrushFromMaster(NotificationsColor, ColorPackPalette.DefaultNotifications);
    public Brush PrimaryTextBrush => BrushFromMaster(PrimaryText, ColorPackPalette.DefaultPrimaryText);
    public Brush SecondaryTextBrush => BrushFromMaster(SecondaryText, ColorPackPalette.DefaultSecondaryText);
    public Brush HighlightTextBrush => BrushFromMaster(HighlightText, ColorPackPalette.DefaultHighlightText);

    public string DetailsPreviewTabText
    {
        get
        {
            var localized = Loc.Get("ColorPreviewTabDetails");
            if (!string.Equals(localized, "ColorPreviewTabDetails", StringComparison.Ordinal))
            {
                return localized;
            }

            return Loc.ActiveLanguage switch
            {
                "fr" => "DÉTAILS",
                "es" => "DETALLES",
                _ => "DETAILS"
            };
        }
    }

    public string PreviewSelectionTitle => Loc.Format(
        "ColorPreviewEditingFormat",
        Loc.Get(GetPreviewFamilyLabelKey(selectedPreviewFamilyKey)));

    public string PreviewSelectionDescription => Loc.Get(GetPreviewFamilyDescriptionKey(selectedPreviewFamilyKey));

    public Brush PreviewSelectionBrush => BrushFromMaster(
        GetMasterColor(selectedPreviewFamilyKey),
        GetDefaultColor(selectedPreviewFamilyKey));

    public string PreviewSuggestedSceneText => Loc.Format(
        "ColorPreviewSuggestedViewFormat",
        Loc.Get(GetPreviewSuggestedSceneLabelKey(selectedPreviewFamilyKey)));

    public Brush PreviewBackgroundBrush => previewBackgroundBrush;
    public Brush PreviewSurfaceBrush => previewSurfaceBrush;
    public Brush PreviewTopBarBrush => previewTopBarBrush;
    public Brush PreviewBottomBarBrush => previewBottomBarBrush;
    public Brush PreviewFocusBrush => previewFocusBrush;
    public Brush PreviewPlayBrush => previewPlayBrush;
    public Brush PreviewTextBrush => previewTextBrush;
    public Brush PreviewSecondaryTextBrush => previewSecondaryTextBrush;
    public Brush PreviewHighlightTextBrush => previewHighlightTextBrush;
    public Brush PreviewBorderBrush => previewBorderBrush;
    public Brush PreviewAccentBrush => previewAccentBrush;
    public Brush PreviewProgressBackgroundBrush => previewProgressBackgroundBrush;
    public Brush PreviewNotificationBrush => previewNotificationBrush;
    public Brush PreviewNotificationBorderBrush => previewNotificationBorderBrush;

    public string GeneratedColorCountText => Loc.Format(
        "ColorGeneratedCountFormat",
        ColorPackGeneratorService.CountTemplateColors());

    public string StatusText
    {
        get => statusText;
        private set
        {
            if (statusText == value)
            {
                return;
            }

            statusText = value;
            OnPropertyChanged();
        }
    }

    private void SetPaletteValue(ref string field, string? value, string propertyName, string brushPropertyName)
    {
        var next = value ?? string.Empty;
        if (field == next)
        {
            return;
        }

        if (!suppressDirtyState && !restoringPalette)
            RememberPalette();
        var familyKey = PropertyNameToPreviewFamilyKey(propertyName);
        // Chosen by hand: this colour stops following the main ones
        if (!restoringPalette && familyKey is not null) automaticColors.Remove(familyKey);
        field = next;
        OnPropertyChanged(propertyName);
        OnPropertyChanged(brushPropertyName);
        if (propertyName == nameof(PrimaryText))
            OnPropertyChanged(nameof(ActiveButtonTextBrush));
        if (restoringPalette) return;
        comparingPalette = false;
        MarkDirty();

        if (familyKey is not null)
        {
            SelectPreviewFamily(familyKey, switchScene: familyKey != selectedPreviewFamilyKey);
        }

        if (CurrentColorsAreValid())
        {
            if (!suppressDirtyState)
            {
                // Expert settings give way to the colour just chosen, not to the ones that follow it
                ReconcileExpertOverrides();
                if (familyKey is not null) UpdateAutomaticColors(familyKey);
            }
            RefreshPreview();
            StatusText = expertOverrides.Count == 0 ? Loc.Get("ColorStatusPaletteUpdated") : Loc.Format("ExpertStatus", expertOverrides.Count);

        }
    }

    // Recomputes the automatic colours: all of them, or those made from one main colour
    private void UpdateAutomaticColors(string? changedKey = null)
    {
        var wasRestoring = restoringPalette;
        restoringPalette = true;
        try
        {
            foreach (var key in automaticColors.Where(key => changedKey == null || AutomaticPalette.DependsOn(key, changedKey)).ToList())
                SetMasterColor(key, AutomaticPalette.Compute(key, GetMasterColor));
        }
        finally { restoringPalette = wasRestoring; }
    }

    // Colours without a row: automatic, except in the projects made before the short list
    private static IEnumerable<string> UnlistedColors => AutomaticPalette.Keys.Where(key => !MainRows.Contains(key));

    private void FollowMainColorsClick(object sender, RoutedEventArgs e)
    {
        FinishPickerGesture();
        if (!CurrentColorsAreValid() || UnlistedColors.All(automaticColors.Contains)) return;
        RememberPalette();
        automaticColors.UnionWith(UnlistedColors);
        UpdateAutomaticColors();
        comparingPalette = false;
        MarkDirty();
        RefreshPreview();
        StatusText = Loc.Get("ColorStatusPaletteUpdated");
    }

    private void ChooseColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        FinishPickerGesture();
        SelectPreviewFamily(key);
    }

    public string SelectedPaletteName => Loc.Get(GetPreviewFamilyLabelKey(selectedPreviewFamilyKey));

    private string EffectivePickerHex(string key)
    {
        var value = GetMasterColor(key);
        return ColorPackGeneratorService.IsValidMasterColor(value)
            ? ColorPackGeneratorService.NormalizeMasterColor(value) : GetDefaultColor(key);
    }

    private void SyncInlinePicker()
    {
        if (detailedPreviews || InlineHex == null || pickerGestureKey != null) return;
        var color = ParseMediaColor(EffectivePickerHex(selectedPreviewFamilyKey));
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        pickerValue = max;
        pickerSaturation = max == 0 ? 0 : delta / max;
        pickerHue = delta == 0 ? (pickerSyncedKey == selectedPreviewFamilyKey ? pickerHue : 0)
            : max == r ? 60 * ((g - b) / delta % 6)
            : max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        pickerSyncedKey = selectedPreviewFamilyKey;
        if (pickerHue < 0) pickerHue += 360;
        var original = GetDefaultColor(selectedPreviewFamilyKey);
        InlineOriginalSwatch.Background = new SolidColorBrush(ParseMediaColor(original));
        InlineOriginalHex.Text = original;
        DrawInlinePicker(true);
        var automatic = IsAutomatic(selectedPreviewFamilyKey);
        InlineAutomatic.Visibility = automatic ? Visibility.Visible : Visibility.Collapsed;
        InlineReset.Content = Loc.Get(CanBeAutomatic(selectedPreviewFamilyKey) ? "ColorStudioAutoText" : "ColorStudioResetOne");
    }

    private static Color PickerHsv(double h, double s, double v)
    {
        h = (h % 360 + 360) % 360;
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var rgb = h < 60 ? (c, x, 0d) : h < 120 ? (x, c, 0d) : h < 180 ? (0d, c, x)
            : h < 240 ? (0d, x, c) : h < 300 ? (x, 0d, c) : (c, 0d, x);
        return Color.FromRgb((byte)Math.Round((rgb.Item1 + m) * 255),
            (byte)Math.Round((rgb.Item2 + m) * 255), (byte)Math.Round((rgb.Item3 + m) * 255));
    }

    private string CurrentPickerHex()
    {
        var color = PickerHsv(pickerHue, pickerSaturation, pickerValue);
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    private void DrawInlinePicker(bool updateHex)
    {
        if (InlineSquareCursor == null || InlineSquareCursorInner == null || InlineHueCursor == null ||
            InlineSwatch == null || InlineCurrentHex == null || InlineHex == null) return;
        var color = PickerHsv(pickerHue, pickerSaturation, pickerValue);
        var hueBrush = new SolidColorBrush(PickerHsv(pickerHue, 1, 1));
        InlineHueLayer.Background = hueBrush;
        InlineHueCursor.Fill = hueBrush;
        InlineSquareCursorInner.Fill = new SolidColorBrush(color);
        InlineSwatch.Background = new SolidColorBrush(color);
        Canvas.SetLeft(InlineSquareCursor, pickerSaturation * Math.Max(0, InlineSquare.ActualWidth - 15));
        Canvas.SetTop(InlineSquareCursor, (1 - pickerValue) * Math.Max(0, InlineSquare.ActualHeight - 15));
        Canvas.SetLeft(InlineHueCursor, pickerHue / 360 * Math.Max(0, InlineHue.ActualWidth - 14));
        Canvas.SetTop(InlineHueCursor, 3);
        InlineCurrentHex.Text = CurrentPickerHex();
        if (updateHex) InlineHex.Text = CurrentPickerHex();
    }

    private void PickerSizeChanged(object sender, SizeChangedEventArgs e) => DrawInlinePicker(false);

    private void PickerMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement target) return;
        target.Focus();
        FinishPickerGesture();
        comparingPalette = false;
        OnPropertyChanged(nameof(IsOriginalPalettePreview));
        pickerGestureKey = selectedPreviewFamilyKey;
        if (!target.CaptureMouse()) { pickerGestureKey = null; return; }
        MovePicker(target, e.GetPosition(target));
        RenderPickerDraft();
        e.Handled = true;
    }

    private void PickerMouseMove(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement target && target.IsMouseCaptured && pickerGestureKey != null)
            MovePicker(target, e.GetPosition(target));
    }

    private void MovePicker(FrameworkElement target, Point position)
    {
        if (target == InlineHue)
            pickerHue = 360 * Math.Clamp((position.X - 7) / Math.Max(1, target.ActualWidth - 14), 0, 1);
        else
        {
            pickerSaturation = Math.Clamp(position.X / Math.Max(1, target.ActualWidth), 0, 1);
            pickerValue = 1 - Math.Clamp(position.Y / Math.Max(1, target.ActualHeight), 0, 1);
        }
        DrawInlinePicker(true);
        pickerDraftHex = CurrentPickerHex();
        InlineAutomatic.Visibility = Visibility.Collapsed;
        if (!pickerTimer.IsEnabled) pickerTimer.Start();
    }

    private void RenderPickerDraft()
    {
        pickerTimer.Stop();
        if (pickerGestureKey != null && pickerDraftHex != null)
            RenderDraftPalette(pickerGestureKey, pickerDraftHex);
    }

    private void PickerMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement target || !target.IsMouseCaptured) return;
        MovePicker(target, e.GetPosition(target));
        target.ReleaseMouseCapture();
        FinishPickerGesture();
        e.Handled = true;
    }

    private void PickerLostCapture(object sender, MouseEventArgs e) => FinishPickerGesture();

    private void FinishPickerGesture()
    {
        pickerTimer.Stop();
        var key = pickerGestureKey;
        var value = pickerDraftHex;
        pickerGestureKey = null;
        pickerDraftHex = null;
        if (key == null) return;
        if (value != null && !string.Equals(value, EffectivePickerHex(key), StringComparison.OrdinalIgnoreCase))
            SetMasterColor(key, value);
        else RefreshPreview();
    }

    private void PickerKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
        if (Keyboard.Modifiers != ModifierKeys.None && Keyboard.Modifiers != ModifierKeys.Shift) return;
        var step = Keyboard.Modifiers == ModifierKeys.Shift ? 0.05 : 0.01;
        if (sender == InlineHue)
            pickerHue = (pickerHue + (e.Key is Key.Right or Key.Up ? 1 : -1) * step * 360 + 360) % 360;
        else if (e.Key is Key.Left or Key.Right)
            pickerSaturation = Math.Clamp(pickerSaturation + (e.Key == Key.Right ? step : -step), 0, 1);
        else pickerValue = Math.Clamp(pickerValue + (e.Key == Key.Up ? step : -step), 0, 1);
        var value = CurrentPickerHex();
        comparingPalette = false;
        if (!string.Equals(value, EffectivePickerHex(selectedPreviewFamilyKey), StringComparison.OrdinalIgnoreCase))
            SetMasterColor(selectedPreviewFamilyKey, value);
        else { DrawInlinePicker(true); RefreshPreview(); }
        e.Handled = true;
    }

    private void CommitPickerHex()
    {
        if (detailedPreviews || InlineHex == null) return;
        var value = InlineHex.Text.Trim();
        if (Regex.IsMatch(value, @"^#[0-9a-fA-F]{6}$") &&
            !string.Equals(value, EffectivePickerHex(selectedPreviewFamilyKey), StringComparison.OrdinalIgnoreCase))
            SetMasterColor(selectedPreviewFamilyKey, value.ToUpperInvariant());
        else SyncInlinePicker();
    }

    private void PickerHexLostFocus(object sender, KeyboardFocusChangedEventArgs e) => CommitPickerHex();

    private void PickerHexKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { CommitPickerHex(); e.Handled = true; }
        else if (e.Key == Key.Escape) { SyncInlinePicker(); e.Handled = true; }
    }

    private bool ColorIsModified(string key)
    {
        var value = GetMasterColor(key);
        // Older projects: an empty button text follows the main text
        if (CanBeAutomatic(key)) return !IsAutomatic(key) && !string.IsNullOrWhiteSpace(value);
        return !string.Equals(value, GetDefaultColor(key), StringComparison.OrdinalIgnoreCase);
    }

    public string ModifiedColorCountText
    {
        get
        {
            var count = PaletteRows?.Children.OfType<Button>().Count(row => row.Tag is string key && ColorIsModified(key)) ?? 0;
            return Loc.Format(count == 1 ? "ColorStudioModifiedOne" : "ColorStudioModifiedCount", count);
        }
    }

    private void UpdatePickerIndicators()
    {
        if (PaletteRows == null) return;
        foreach (var row in PaletteRows.Children.OfType<Button>())
            if (row.Tag is string key && row.Content is Grid grid && grid.Children.OfType<System.Windows.Shapes.Ellipse>().LastOrDefault() is { } dot)
            {
                dot.Opacity = ColorIsModified(key) ? 1 : 0;
                if (ExtraPaletteColors.Contains(key) && grid.Children.OfType<Border>().FirstOrDefault() is { } swatch)
                    swatch.Background = new SolidColorBrush(ParseMediaColor(EffectivePickerHex(key)));
                if (CanBeAutomatic(key) && grid.Children.OfType<StackPanel>().FirstOrDefault() is { Children.Count: 2 } texts)
                    texts.Children[1].Visibility = IsAutomatic(key) ? Visibility.Visible : Visibility.Collapsed;
            }
        FixedColorsNotice.Visibility = UnlistedColors.All(automaticColors.Contains) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PreviewFullscreenClick(object sender, RoutedEventArgs e)
    {
        FinishPickerGesture();
        var scene = ((Viewbox)PreviewResourceHost.Child).Child;
        if (scene == null) return;
        var full = new Window
        {
            Owner = OwnerWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = System.Windows.WindowStyle.None, WindowState = System.Windows.WindowState.Maximized,
            ResizeMode = System.Windows.ResizeMode.NoResize, ShowInTaskbar = false, Background = Brushes.Black,
            Title = Loc.Get("LoginFullscreen"),
            Content = new Border { Background = new VisualBrush(scene) { Stretch = Stretch.Uniform } }
        };
        full.PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) full.Close(); };
        full.MouseLeftButtonUp += (_, _) => full.Close();
        full.ShowDialog();
    }

    private void RenderDraftPalette(string key, string value)
    {
        try
        {
            var chosen = BuildPalette(key, value);
            var overrides = new Dictionary<string,string>(chosen.ExpertOverrides);
            chosen.ExpertOverrides.Clear();
            var next = ColorPackGeneratorService.Generate(chosen);
            ExpertColorService.RemoveAffectedOverrides(AutomaticXaml(), next, overrides);
            var draft = BuildPalette(key, value, followDraft: true);
            draft.ExpertOverrides.Clear();
            foreach (var pair in overrides) draft.ExpertOverrides[pair.Key] = pair.Value;
            RenderPalette(draft);
        }
        catch { }
    }

    private void PaletteFieldGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement element && element.Tag is string key)
        {
            SelectPreviewFamily(key);
        }
    }

    private void SelectPreviewFamily(string key, bool switchScene = true)
    {
        selectedPreviewFamilyKey = key;
        OnPropertyChanged(nameof(SelectedPaletteName));
        SyncInlinePicker();
        CurrentColorPreviewScenes.ApplyContext(PreviewResourceHost,key=="CinematicOverlay"?"CinematicOverlayTintBrush":null);
        OnPropertyChanged(nameof(PreviewSelectionTitle));
        OnPropertyChanged(nameof(PreviewSelectionDescription));
        OnPropertyChanged(nameof(PreviewSelectionBrush));
        OnPropertyChanged(nameof(PreviewSuggestedSceneText));
        OnPropertyChanged(nameof(SelectedPaletteHex));
        if (PaletteRows != null)
            foreach (var row in PaletteRows.Children.OfType<Button>())
            {
                var selected = Equals(row.Tag, key);
                if (selected)
                {
                    row.SetResourceReference(BackgroundProperty, "SelectedSurfaceBrush");
                    row.SetResourceReference(BorderBrushProperty, "WarningBorderBrush");
                }
                else
                {
                    row.Background = Brushes.Transparent;
                    row.BorderBrush = Brushes.Transparent;
                }
            }

        if (!switchScene)
        {
            return;
        }

        if (!detailedPreviews)
        {
            ShowCurrentColorScene(key switch
            {
                "PrimaryAccent" or "Badges" => "Social",
                "OutgoingMessages" => "Messages",
                "SecondaryAccent" or "Background" => "Accueil",
                "TopBar" or "PillBackground" or "PillText" => "Accueil",
                "PanelBorder" => "Panneaux",
                "ActionButtons" or "Progress" or "ActiveButtons" or "ActiveButtonText" => "Fiche de jeu",
                "Menus" => "Panneaux",
                "Cards" or "Border" or "PrimaryText" or "SecondaryText" or "HighlightText" => "Accueil",
                _ => "Mes jeux"
            });
            return;
        }
        if(key=="CinematicOverlay"){ShowCurrentColorScene("Mes jeux");return;}
        if (key is "ActiveButtons" or "ActiveButtonText") { ShowCurrentColorScene("Fiche de jeu"); return; }
        if(key=="OutgoingMessages"){ShowCurrentColorScene("Messages");return;}
        var scene = GetPreviewSuggestedScene(key);
        switch (scene)
        {
            case "Menus":
                PreviewMenusTab.IsChecked = true;
                if (key == "CinematicOverlay" && !suppressDirtyState)
                {
                    PreviewCinematicOverlay.IsChecked = true;
                }
                break;
            case "Hub":
                PreviewHubTab.IsChecked = true;
                break;
            case "Social":
                PreviewSocialTab.IsChecked = true;
                break;
            case "Details":
                PreviewDetailsTab.IsChecked = true;
                break;
            default:
                PreviewMainTab.IsChecked = true;
                break;
        }
    }

    private static string? PropertyNameToPreviewFamilyKey(string propertyName) => propertyName switch
    {
        nameof(Badges) => "Badges",
        nameof(ActiveButtons) => "ActiveButtons",
        nameof(ActiveButtonText) => "ActiveButtonText",
        nameof(OutgoingMessages) => "OutgoingMessages",
        nameof(PrimaryAccent) => "PrimaryAccent",
        nameof(SecondaryAccent) => "SecondaryAccent",
        nameof(FocusColor) => "Focus",
        nameof(ActionButtonsColor) => "ActionButtons",
        nameof(ProgressColor) => "Progress",
        nameof(BackgroundColor) => "Background",
        nameof(BarsColor) => "Bars",
        nameof(MenusColor) => "Menus",
        nameof(CinematicOverlayColor) => "CinematicOverlay",
        nameof(MenuHeaderColor) => "MenuHeader",
        nameof(CardsColor) => "Cards",
        nameof(BorderColor) => "Border",
        nameof(NotificationsColor) => "Notifications",
        nameof(PrimaryText) => "PrimaryText",
        nameof(SecondaryText) => "SecondaryText",
        nameof(HighlightText) => "HighlightText",
        _ => null
    };

    private static string GetPreviewFamilyLabelKey(string key) => key switch
    {
        _ when ExtraPaletteColors.Contains(key) => ExtraPaletteColors.Label(key),
        "Badges" => "ColorBadges",
        "ActiveButtons" => "ExpertActiveButtons",
        "ActiveButtonText" => "ExpertActiveButtonForeground",
        "OutgoingMessages" => "ExpertOutgoingMessages",
        "PrimaryAccent" => "ColorPrimaryAccent",
        "SecondaryAccent" => "ColorSecondaryAccent",
        "Focus" => "ExpertGameBorder",
        "ActionButtons" => "ColorActionButtons",
        "Progress" => "ColorProgress",
        "Background" => "ExpertPagesBackground",
        "Bars" => "ColorBars",
        "Menus" => "ExpertPanelsBackground",
        "CinematicOverlay" => "ExpertCinematic",
        "MenuHeader" => "ExpertBottomShade",
        "Cards" => "ExpertRowsBackground",
        "Border" => "ColorBorder",
        "Notifications" => "ColorNotifications",
        "PrimaryText" => "ExpertPrimaryText",
        "SecondaryText" => "ExpertSecondaryText",
        "HighlightText" => "ExpertHighlightText",
        _ => "ColorPrimaryAccent"
    };

    private static string GetPreviewFamilyDescriptionKey(string key) =>
        ExtraPaletteColors.Contains(key) ? ExtraPaletteColors.Description(key) : key switch
        {
            // Same setting as in the expert mode: same name and same explanation
            "Background" => "ExpertUsageSecondaryViewBackground",
            "Cards" => "ExpertUsageOverlayMenu_Mid",
            "Menus" => "ExpertUsageBackgroundMenu",
            "PrimaryText" => "ExpertUsageTextBrush",
            "SecondaryText" => "ExpertUsageTextAltBrush",
            "HighlightText" => "ExpertUsageTextHighlightBrush",
            "Focus" => "ExpertUsageFocusGameBorderBrush",
            "ActiveButtons" => "ExpertUsageActiveButtonBackgroundBrush",
            "OutgoingMessages" => "ExpertUsageOutgoingMessageBackgroundBrush",
            "MenuHeader" => "ExpertUsageShadeBottom",
            "CinematicOverlay" => "ExpertUsageCinematicOverlayTintBrush",
            _ => $"ColorPreviewImpact_{key}"
        };

    private static string GetPreviewSuggestedScene(string key) => key switch
    {
        "Menus" or "CinematicOverlay" or "Cards" or "Focus" or "Border" or "Bars" or
            "PrimaryText" or "SecondaryText" or "HighlightText" => "Menus",
        "Background" or "SecondaryAccent" => "Hub",
        "Progress" => "Details",
        "Badges" or "ActiveButtons" or "ActiveButtonText" => "Social",
        "OutgoingMessages" => "Messages",
        _ => "Main"
    };

    private static string GetPreviewSuggestedSceneLabelKey(string key) => GetPreviewSuggestedScene(key) switch
    {
        "Menus" => "ColorPreviewTabMenus",
        "Hub" => "ColorPreviewTabHub",
        "Details" => "ColorPreviewTabDetails",
        "Social" => "ColorPreviewTabSocial",
        "Messages" => "SceneMessages",
        _ => "CreatorMyGames"
    };

    private void ResetPaletteClick(object sender, RoutedEventArgs e)
    {
        if (CreatorDialog.Show(OwnerWindow, Loc.Get("DialogResetPaletteMessage"),
            Loc.Get("DialogResetPaletteTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        RememberPalette();
        ApplyPalette(new PaletteSnapshot(PaletteKeys.ToDictionary(key => key, AutomaticPalette.Default), new(), new(AutomaticPalette.Keys), new()));
        SelectPreviewFamily("Background");
        StatusText = Loc.Get("ColorStatusPaletteReset");
    }

    private void NewProjectClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges())
        {
            return;
        }

        suppressDirtyState = true;
        try
        {
            currentPackId = string.Empty;
            currentProjectPath = null;
            PackNameTextBox.Text = string.Empty;
            AuthorTextBox.Text = string.Empty;
            VersionTextBox.Text = Loc.Get("DefaultVersion");
            DescriptionTextBox.Text = string.Empty;
            communityPreviewPath = null;
            RefreshCommunityPreviewUi();
            RefreshPackIdUi();
            expertOverrides.Clear(); extraColors.Clear(); previousAutomaticXaml = null;
            Badges = ColorPackPalette.Start.Badges;
            ActiveButtons = ColorPackPalette.Start.ActiveButtons;
            ActiveButtonText = string.Empty;
            OutgoingMessages = ColorPackPalette.Start.OutgoingMessages;
            PrimaryAccent = ColorPackPalette.Start.PrimaryAccent;
            SecondaryAccent = ColorPackPalette.Start.SecondaryAccent;
            FocusColor = ColorPackPalette.Start.Focus;
            ActionButtonsColor = ColorPackPalette.Start.ActionButtons;
            ProgressColor = ColorPackPalette.Start.Progress;
            BackgroundColor = ColorPackPalette.Start.Background;
            BarsColor = ColorPackPalette.Start.Bars;
            MenusColor = ColorPackPalette.Start.Menus;
            CinematicOverlayColor = ColorPackPalette.Start.CinematicOverlay;
            MenuHeaderColor = ColorPackPalette.Start.MenuHeader;
            CardsColor = ColorPackPalette.Start.Cards;
            BorderColor = ColorPackPalette.Start.Border;
            NotificationsColor = ColorPackPalette.Start.Notifications;
            PrimaryText = ColorPackPalette.Start.PrimaryText;
            SecondaryText = ColorPackPalette.Start.SecondaryText;
            HighlightText = ColorPackPalette.Start.HighlightText;
            automaticColors = new(AutomaticPalette.Keys);
            UpdateAutomaticColors();
            RefreshPreview();
            SelectPreviewFamily("Background");
            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".acpc");
            ResetProjectUi();
            StatusText = Loc.Get("ColorStatusNewProject");
        }
        finally
        {
            suppressDirtyState = false;
        }
    }

    private void OpenProjectClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogOpenColorProject"),
            Filter = PackCreatorWindow.ProjectFilter("FilterOpenColorProject"),
            CheckFileExists = true
        };

        if (dialog.ShowDialog(OwnerWindow) == true
            && !PackCreatorWindow.OpenInMatchingSection(OwnerWindow, dialog.FileName))
        {
            OpenProjectFile(dialog.FileName);
        }
    }

    internal void OpenProjectFile(string projectPath, bool recovery = false)
    {
        if (!ConfirmDiscardChanges())
        {
            return;
        }

        try
        {
            var document = ColorPackProjectService.Load(projectPath);
            suppressDirtyState = true;
            currentPackId = string.IsNullOrWhiteSpace(document.PackId)
                ? CreatePackId(document.PackName)
                : document.PackId.Trim();
            PackNameTextBox.Text = document.PackName;
            AuthorTextBox.Text = document.Author;
            VersionTextBox.Text = document.Version;
            DescriptionTextBox.Text = document.Description;
            communityPreviewPath = document.CommunityPreviewPath;
            RefreshCommunityPreviewUi();
            RefreshPackIdUi();
            Badges = document.Badges;
            ActiveButtons = document.ActiveButtons;
            ActiveButtonText = document.ActiveButtonText;
            OutgoingMessages = document.OutgoingMessages;
            expertOverrides = new(document.ExpertOverrides); extraColors = new(document.ExtraColors); previousAutomaticXaml = null;
            PrimaryAccent = document.PrimaryAccent;
            SecondaryAccent = document.SecondaryAccent;
            FocusColor = document.Focus;
            ActionButtonsColor = document.ActionButtons;
            ProgressColor = document.Progress;
            BackgroundColor = document.Background;
            BarsColor = document.Bars;
            MenusColor = document.Menus;
            CinematicOverlayColor = document.CinematicOverlay;
            MenuHeaderColor = document.MenuHeader;
            CardsColor = document.Cards;
            BorderColor = document.Border;
            NotificationsColor = document.Notifications;
            PrimaryText = document.PrimaryText;
            SecondaryText = document.SecondaryText;
            HighlightText = document.HighlightText;
            automaticColors = new(document.AutomaticColors);
            currentProjectPath = recovery ? null : projectPath;
            if (!recovery)
            {
                (OwnerWindow as PackCreatorWindow)?.RememberProject(projectPath);
                (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(Path.GetExtension(projectPath));
            }
            isDirty = recovery || string.IsNullOrWhiteSpace(document.PackId);
            ResetProjectUi();
            RefreshPreview();
            StatusText = recovery ? Loc.Get("RecoveryStatus") : Loc.Format("StatusProjectOpened", Path.GetFileName(projectPath));
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorColorProjectOpen"), exception);
        }
        finally
        {
            suppressDirtyState = false;
        }
    }

    internal void WriteProject(string path)
    {
        ColorPackProjectService.Save(
            path,
            BuildProjectDocument());
    }

    private void SaveProjectClick(object sender, RoutedEventArgs e)
    {
        SaveProject(false);
    }

    private void OfferProjectSave(string exportFolder) =>
        ProjectSaveOffer.AfterExport(OwnerWindow, currentProjectPath, isDirty, exportFolder, PackNameTextBox.Text, ".acpc",
            target => SaveProject(forceChoosePath: false, targetPath: target));

    private bool SaveProject(bool forceChoosePath, string? targetPath = null)
    {
        if (!ValidateColors(showMessage: true))
        {
            return false;
        }

        var path = targetPath ?? (forceChoosePath ? null : currentProjectPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            var dialog = new SaveFileDialog
            {
                Title = Loc.Get("DialogSaveColorProject"),
                Filter = Loc.Get("FilterSaveColorProject"),
                DefaultExt = ".acpc",
                AddExtension = true,
                FileName = MakeSafeFileName(PackNameTextBox.Text) + ".acpc"
            };

            if (dialog.ShowDialog(OwnerWindow) != true)
            {
                return false;
            }

            path = dialog.FileName;
        }

        try
        {
            EnsurePackId();
            WriteProject(path);
            currentProjectPath = path;
            (OwnerWindow as PackCreatorWindow)?.RememberProject(path);
            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".acpc");
            NotifyUi();
            StatusText = Loc.Format("StatusProjectSaved", Path.GetFileName(path));
            return true;
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorColorProjectSave"), exception);
            return false;
        }
    }

    private bool ValidateExport()
    {
        NormalizeMetadataFields();
        EnsurePackId();
        return ValidateCommunity(PackValidationOperation.Export) && ValidateProject();
    }

    private async void ImportIntoPlayniteClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateExport()) return;
        await PlaynitePackImport.ImportAsync(OwnerWindow, PackArchiveKind.Color, GenerateZip, status => StatusText = status);
    }

    private void GenerateZip(string destinationPath)
    {
        var packId = currentPackId!;
        var name = PackNameTextBox.Text;
        var author = AuthorTextBox.Text;
        var version = VersionTextBox.Text;
        var description = DescriptionTextBox.Text;
        var preview = communityPreviewPath;
        var payload = BuildPalette();
        ProcessingWindow.Run(OwnerWindow, Loc.Get("ColorStatusGeneratingPack"), report =>
            ColorPackExportService.Export(
                destinationPath, packId, name, author, version, description, preview,
                payload), allowCancel: true);
    }

    private async void TestInThemeClick(object sender, RoutedEventArgs e)
    {
        if (!ContentReady) return;
        await PlayniteLoginPreview.TestPackAsync(OwnerWindow, PackArchiveKind.Color,
            directory => File.WriteAllText(Path.Combine(directory, "colors.xaml"), ColorPackGeneratorService.Generate(BuildPalette())),
            status => StatusText = status);
    }

    private void ExportZipClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateExport()) return;

        var dialog = new SaveFileDialog
        {
            Title = Loc.Get("DialogExportColorPack"),
            Filter = Loc.Get("FilterColorPackZip"),
            InitialDirectory = CreatorPreferences.Current.ExportInitialDirectory,
            DefaultExt = ".zip",
            AddExtension = true,
            FileName = MakeSafeFileName(PackNameTextBox.Text) + ".zip"
        };

        if (dialog.ShowDialog(OwnerWindow) != true)
        {
            return;
        }

        try
        {
            GenerateZip(dialog.FileName);

            StatusText = Loc.Format("ColorStatusPackExported", Path.GetFileName(dialog.FileName));
            OfferProjectSave(Path.GetDirectoryName(dialog.FileName)!);
            ProcessingWindow.ShowExportCompleted(OwnerWindow, dialog.FileName);
        }
        catch (OperationCanceledException)
        {
            StatusText = Loc.Get("ProcessingCancelled");
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorColorPackExport"), exception);
        }
    }


    private void ShareCommunityPackClick(object sender, RoutedEventArgs e)
    {
        const string submissionUrl = "https://github.com/Mike-Aniki/AnikiCommunityPacks/issues/new?template=color-pack-submission.yml";

        NormalizeMetadataFields();
        EnsurePackId();
        if (!ValidateProject() || !ValidateCommunity(PackValidationOperation.Publish))
        {
            return;
        }

        try
        {
            var packId = currentPackId!;
            var name = PackNameTextBox.Text;
            var author = AuthorTextBox.Text;
            var version = VersionTextBox.Text;
            var description = DescriptionTextBox.Text;
            var preview = communityPreviewPath;
            var payload = BuildPalette();
            CommunitySubmissionService.PrepareAndOpen(
                OwnerWindow,
                new CommunitySubmissionContext
                {
                    PackId = currentPackId,
                    Kind = PackArchiveKind.Color,
                    PackName = PackNameTextBox.Text,
                    Author = AuthorTextBox.Text,
                    Version = VersionTextBox.Text
                },
                submissionUrl,
                destination => ProcessingWindow.Run(OwnerWindow, Loc.Get("ColorStatusGeneratingPack"), report =>
                    ColorPackExportService.Export(
                        destination, packId, name, author, version, description, preview,
                        payload), allowCancel: true),
                text => StatusText = text,
                OfferProjectSave);
        }
        catch (OperationCanceledException)
        {
            StatusText = Loc.Get("ProcessingCancelled");
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorCommunitySharePrepare"), exception);
        }
    }

    private bool ValidateProject()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(PackNameTextBox.Text))
        {
            errors.Add(Loc.Get("ColorValidationEnterPackName"));
        }

        if (string.IsNullOrWhiteSpace(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("ColorValidationEnterVersion"));
        }
        else if (!IsValidPackVersion(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("ValidationInvalidVersion"));
        }

        AddColorValidationErrors(errors);

        if (errors.Count == 0)
        {
            StatusText = Loc.Get("ColorStatusProjectValid");
            return true;
        }

        StatusText = Loc.Get("StatusValidationFailed");
        CreatorDialog.Show(
            OwnerWindow,
            string.Join("\n\n", errors),
            Loc.Get("ColorValidationIncompleteTitle"),
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        return false;
    }

    private bool ValidateColors(bool showMessage)
    {
        var errors = new List<string>();
        AddColorValidationErrors(errors);
        if (errors.Count == 0)
        {
            return true;
        }

        if (showMessage)
        {
            CreatorDialog.Show(
                OwnerWindow,
                string.Join("\n", errors),
                Loc.Get("ColorValidationIncompleteTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        return false;
    }

    private void AddColorValidationErrors(List<string> errors)
    {
        AddColorError(errors, Loc.Get("ColorBadges"), Badges);
        AddColorError(errors, Loc.Get("ExpertActiveButtons"), ActiveButtons);
        if (!string.IsNullOrWhiteSpace(ActiveButtonText))
            AddColorError(errors, Loc.Get("ExpertActiveButtonForeground"), ActiveButtonText);
        AddColorError(errors, Loc.Get("ExpertOutgoingMessages"), OutgoingMessages);
        AddColorError(errors, Loc.Get("ColorPrimaryAccent"), PrimaryAccent);
        AddColorError(errors, Loc.Get("ColorSecondaryAccent"), SecondaryAccent);
        AddColorError(errors, Loc.Get("ExpertGameBorder"), FocusColor);
        AddColorError(errors, Loc.Get("ColorActionButtons"), ActionButtonsColor);
        AddColorError(errors, Loc.Get("ColorProgress"), ProgressColor);
        AddColorError(errors, Loc.Get("ExpertPagesBackground"), BackgroundColor);
        AddColorError(errors, Loc.Get("ColorBars"), BarsColor);
        AddColorError(errors, Loc.Get("ExpertPanelsBackground"), MenusColor);
        AddColorError(errors, Loc.Get("ExpertCinematic"), CinematicOverlayColor);
        AddColorError(errors, Loc.Get("ExpertBottomShade"), MenuHeaderColor);
        AddColorError(errors, Loc.Get("ExpertRowsBackground"), CardsColor);
        AddColorError(errors, Loc.Get("ColorBorder"), BorderColor);
        AddColorError(errors, Loc.Get("ColorNotifications"), NotificationsColor);
        AddColorError(errors, Loc.Get("ExpertPrimaryText"), PrimaryText);
        AddColorError(errors, Loc.Get("ExpertSecondaryText"), SecondaryText);
        AddColorError(errors, Loc.Get("ExpertHighlightText"), HighlightText);
    }

    private static void AddColorError(List<string> errors, string label, string value)
    {
        if (!ColorPackGeneratorService.IsValidMasterColor(value))
        {
            errors.Add(Loc.Format("ColorValidationInvalidHex", label));
        }
    }

    private bool CurrentColorsAreValid()
    {
        return ColorPackGeneratorService.IsValidMasterColor(PrimaryAccent) &&
               ColorPackGeneratorService.IsValidMasterColor(Badges) &&
               ColorPackGeneratorService.IsValidMasterColor(ActiveButtons) &&
               (string.IsNullOrWhiteSpace(ActiveButtonText) || ColorPackGeneratorService.IsValidMasterColor(ActiveButtonText)) &&
               ColorPackGeneratorService.IsValidMasterColor(OutgoingMessages) &&
               ColorPackGeneratorService.IsValidMasterColor(SecondaryAccent) &&
               ColorPackGeneratorService.IsValidMasterColor(FocusColor) &&
               ColorPackGeneratorService.IsValidMasterColor(ActionButtonsColor) &&
               ColorPackGeneratorService.IsValidMasterColor(ProgressColor) &&
               ColorPackGeneratorService.IsValidMasterColor(BackgroundColor) &&
               ColorPackGeneratorService.IsValidMasterColor(BarsColor) &&
               ColorPackGeneratorService.IsValidMasterColor(MenusColor) &&
               ColorPackGeneratorService.IsValidMasterColor(CinematicOverlayColor) &&
               ColorPackGeneratorService.IsValidMasterColor(MenuHeaderColor) &&
               ColorPackGeneratorService.IsValidMasterColor(CardsColor) &&
               ColorPackGeneratorService.IsValidMasterColor(BorderColor) &&
               ColorPackGeneratorService.IsValidMasterColor(NotificationsColor) &&
               ColorPackGeneratorService.IsValidMasterColor(PrimaryText) &&
               ColorPackGeneratorService.IsValidMasterColor(SecondaryText) &&
               ColorPackGeneratorService.IsValidMasterColor(HighlightText);
    }

    private Dictionary<string, string> CurrentExtras(string? draftKey, string? draftValue)
    {
        var extras = new Dictionary<string, string>(extraColors);
        if (draftKey != null && draftValue != null && ExtraPaletteColors.Contains(draftKey)) extras[draftKey] = draftValue;
        return extras;
    }

    private ColorPackPalette BuildPalette(string? draftKey = null, string? draftValue = null, bool followDraft = false)
    {
        string Current(string key) => key == draftKey ? draftValue ?? GetMasterColor(key) : GetMasterColor(key);
        string Draft(string key, string value) => key == draftKey ? draftValue ?? value
            : followDraft && draftKey != null && automaticColors.Contains(key) && AutomaticPalette.DependsOn(key, draftKey)
                ? AutomaticPalette.Compute(key, Current) : value;
        return new ColorPackPalette
        {
            Badges = ColorPackGeneratorService.NormalizeMasterColor(Draft("Badges", Badges)),
            ActiveButtons = ColorPackGeneratorService.NormalizeMasterColor(Draft("ActiveButtons", ActiveButtons)),
            ActiveButtonText = string.IsNullOrWhiteSpace(Draft("ActiveButtonText", ActiveButtonText))
                ? string.Empty
                : ColorPackGeneratorService.NormalizeMasterColor(Draft("ActiveButtonText", ActiveButtonText)),
            OutgoingMessages = ColorPackGeneratorService.NormalizeMasterColor(Draft("OutgoingMessages", OutgoingMessages)),
            ExpertOverrides = new(expertOverrides),
            AutomaticColors = PaletteKeys.Where(automaticColors.Contains).ToList(),
            ExtraColors = CurrentExtras(draftKey, draftValue),
            PrimaryAccent = ColorPackGeneratorService.NormalizeMasterColor(Draft("PrimaryAccent", PrimaryAccent)),
            SecondaryAccent = ColorPackGeneratorService.NormalizeMasterColor(Draft("SecondaryAccent", SecondaryAccent)),
            Focus = ColorPackGeneratorService.NormalizeMasterColor(Draft("Focus", FocusColor)),
            ActionButtons = ColorPackGeneratorService.NormalizeMasterColor(Draft("ActionButtons", ActionButtonsColor)),
            Progress = ColorPackGeneratorService.NormalizeMasterColor(Draft("Progress", ProgressColor)),
            Background = ColorPackGeneratorService.NormalizeMasterColor(Draft("Background", BackgroundColor)),
            Bars = ColorPackGeneratorService.NormalizeMasterColor(Draft("Bars", BarsColor)),
            Menus = ColorPackGeneratorService.NormalizeMasterColor(Draft("Menus", MenusColor)),
            CinematicOverlay = ColorPackGeneratorService.NormalizeMasterColor(Draft("CinematicOverlay", CinematicOverlayColor)),
            MenuHeader = ColorPackGeneratorService.NormalizeMasterColor(Draft("MenuHeader", MenuHeaderColor)),
            Cards = ColorPackGeneratorService.NormalizeMasterColor(Draft("Cards", CardsColor)),
            Border = ColorPackGeneratorService.NormalizeMasterColor(Draft("Border", BorderColor)),
            Notifications = ColorPackGeneratorService.NormalizeMasterColor(Draft("Notifications", NotificationsColor)),
            PrimaryText = ColorPackGeneratorService.NormalizeMasterColor(Draft("PrimaryText", PrimaryText)),
            SecondaryText = ColorPackGeneratorService.NormalizeMasterColor(Draft("SecondaryText", SecondaryText)),
            HighlightText = ColorPackGeneratorService.NormalizeMasterColor(Draft("HighlightText", HighlightText))
        };
    }

    private ColorPackProjectDocument BuildProjectDocument()
    {
        var palette = BuildPalette();
        return new ColorPackProjectDocument
        {
            PackId = currentPackId,
            PackName = PackNameTextBox.Text.Trim(),
            Author = AuthorTextBox.Text.Trim(),
            Version = VersionTextBox.Text.Trim(),
            Description = DescriptionTextBox.Text.Trim(),
            CommunityPreviewPath = communityPreviewPath,
            TemplateId = ColorPackPalette.ReferenceTemplateId,
            Badges = palette.Badges,
            ActiveButtons = palette.ActiveButtons,
            ActiveButtonText = palette.ActiveButtonText,
            OutgoingMessages = palette.OutgoingMessages,
            ExpertOverrides = new(expertOverrides),
            AutomaticColors = palette.AutomaticColors,
            ExtraColors = palette.ExtraColors,
            PrimaryAccent = palette.PrimaryAccent,
            SecondaryAccent = palette.SecondaryAccent,
            Focus = palette.Focus,
            ActionButtons = palette.ActionButtons,
            Progress = palette.Progress,
            Background = palette.Background,
            Bars = palette.Bars,
            Menus = palette.Menus,
            CinematicOverlay = palette.CinematicOverlay,
            MenuHeader = palette.MenuHeader,
            Cards = palette.Cards,
            Border = palette.Border,
            Notifications = palette.Notifications,
            PrimaryText = palette.PrimaryText,
            SecondaryText = palette.SecondaryText,
            HighlightText = palette.HighlightText
        };
    }

    private string AutomaticXaml()
    {
        var palette = BuildPalette();
        palette.ExpertOverrides.Clear();
        return ColorPackGeneratorService.Generate(palette);
    }

    private void ReconcileExpertOverrides()
    {
        var next = AutomaticXaml();
        if (previousAutomaticXaml != null)
        {
            var before = ExpertColorService.Resources(previousAutomaticXaml);
            lastSimpleChanges = ExpertColorService.Resources(next).Where(p => !before.TryGetValue(p.Key, out var old) || !XNode.DeepEquals(old, p.Value)).Select(p => p.Key).ToHashSet();
            ExpertColorService.RemoveAffectedOverrides(previousAutomaticXaml, next, expertOverrides);
        }
        previousAutomaticXaml = next;
    }

    private void ExpertModeClick(object sender, RoutedEventArgs e)
    {
        if (!CurrentColorsAreValid()) return;
        comparingPalette = false;
        RefreshPreview();
        var editor = new ExpertPaletteWindow(AutomaticXaml(), expertOverrides, lastSimpleChanges) { Owner = Window.GetWindow(this) };
        new System.Windows.Interop.WindowInteropHelper(editor).EnsureHandle();
        if (editor.ShowDialog() == true)
        {
            RememberPalette();
            comparingPalette = false;
            expertOverrides = editor.Result;
            MarkDirty();
            RefreshPreview();
            StatusText = Loc.Format("ExpertStatus", expertOverrides.Count);
        }
    }

    private PaletteSnapshot CapturePalette() => new(PaletteKeys.ToDictionary(key => key, GetMasterColor), new(expertOverrides), new(automaticColors), new(extraColors));
    private void RememberPalette()
    {
        paletteUndo.Push(CapturePalette()); paletteRedo.Clear(); NotifyUi();
    }
    private void ApplyPalette(PaletteSnapshot snapshot)
    {
        restoringPalette = true;
        try
        {
            foreach (var pair in snapshot.Colors) SetMasterColor(pair.Key, pair.Value);
            expertOverrides = new(snapshot.Overrides);
            automaticColors = new(snapshot.Automatic);
            extraColors = new(snapshot.Extras);
            lastSimpleChanges.Clear();
        }
        finally { restoringPalette = false; }
        comparingPalette = false; MarkDirty(); RefreshPreview(); SelectPreviewFamily(selectedPreviewFamilyKey, false); NotifyUi();
    }
    private void UndoPaletteClick(object sender, RoutedEventArgs e)
    {
        if (paletteUndo.Count == 0) return;
        paletteRedo.Push(CapturePalette()); ApplyPalette(paletteUndo.Pop());
        StatusText = Loc.Get("ColorStatusPaletteUpdated");
    }
    private void RedoPaletteClick(object sender, RoutedEventArgs e)
    {
        if (paletteRedo.Count == 0) return;
        paletteUndo.Push(CapturePalette()); ApplyPalette(paletteRedo.Pop());
        StatusText = Loc.Get("ColorStatusPaletteUpdated");
    }
    private void ResetSelectedColorClick(object sender, RoutedEventArgs e)
    {
        comparingPalette = false;
        var key = selectedPreviewFamilyKey;
        if (ExtraPaletteColors.Contains(key)) { SetExtraColor(key, null); return; }
        var value = GetDefaultColor(key);
        if (string.Equals(value, GetMasterColor(key), StringComparison.OrdinalIgnoreCase))
        {
            if (!AutomaticPalette.Supports(key) || automaticColors.Contains(key)) { RefreshPreview(); return; }
            RememberPalette();
            MarkDirty();
        }
        else SetMasterColor(key, value);
        if (AutomaticPalette.Supports(key)) automaticColors.Add(key);
        RefreshPreview();
    }
    private void ComparePaletteClick(object sender, RoutedEventArgs e)
    {
        FinishPickerGesture();
        var original = sender is FrameworkElement { Tag: "Original" };
        if (comparingPalette == original) return;
        comparingPalette = original;
        RefreshPreview();
    }
    public bool IsOriginalPalettePreview => comparingPalette;
    private void CopyPickerHexClick(object sender, RoutedEventArgs e)
    {
        CommitPickerHex();
        try { System.Windows.Clipboard.SetText(EffectivePickerHex(selectedPreviewFamilyKey)); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }
    public string ComparePaletteText => Loc.Get(comparingPalette ? "ColorStudioShowCustom" : "ColorStudioShowOriginal");
    public string SelectedPaletteHex => IsAutomatic(selectedPreviewFamilyKey)
        ? $"{GetMasterColor(selectedPreviewFamilyKey)} · {Loc.Get("ColorStudioAutomatic")}" : GetMasterColor(selectedPreviewFamilyKey);
    public bool CanUndoPalette => paletteUndo.Count > 0;
    public bool CanRedoPalette => paletteRedo.Count > 0;

    // The expert studio renders the same scenes as the simplified editor.
    internal string? FindExpertResourceScene(string xaml,string resource,string preferred)
    {
        var keys=ExpertPreviewTarget.AffectedKeys(xaml,resource);
        var scenes=ExpertPreviewTarget.Matches(PreviewResourceHost,keys).Select(ExpertPreviewTarget.GetScene).Where(name=>name.Length>0).Distinct().ToList();
        return scenes.Contains(preferred)?preferred:scenes.FirstOrDefault();
    }
    internal bool HasExpertResourceInScene(string xaml,string resource,string scene)=>
        ExpertPreviewTarget.Matches(PreviewResourceHost,ExpertPreviewTarget.AffectedKeys(xaml,resource)).Any(element=>ExpertPreviewTarget.GetScene(element)==scene);

    internal System.Windows.Media.ImageSource RenderExpertScene(string xaml, string scene, string? selectedResource=null, bool highlight=false)
    {
        ShowCurrentColorScene(scene);
        CurrentColorPreviewScenes.ApplyContext(PreviewResourceHost,selectedResource);
        var dictionary = ParsePreviewResourceDictionary(xaml);
        AddCurrentThemeSurfaces(dictionary);
        PreviewResourceHost.Resources.MergedDictionaries.Clear();
        PreviewResourceHost.Resources.MergedDictionaries.Add(dictionary);
        Width = 1600; Height = 1050;
        Measure(new Size(1600,1050)); Arrange(new Rect(0,0,1600,1050)); UpdateLayout();
        var width = Math.Max(1, PreviewResourceHost.ActualWidth);
        var height = Math.Max(1, PreviewResourceHost.ActualHeight);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(width*2), (int)Math.Ceiling(height*2), 192,192,PixelFormats.Pbgra32);
        var snapshot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(width*2),(int)Math.Ceiling(height*2),192,192,PixelFormats.Pbgra32);
        var baseDrawing=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(baseDrawing, BitmapScalingMode.Fant);
        using(var baseContext=baseDrawing.RenderOpen())baseContext.DrawRectangle(new VisualBrush(PreviewResourceHost){Stretch=Stretch.Fill},null,new Rect(0,0,width,height));
        snapshot.Render(baseDrawing);
        var drawing = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.Fant);
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(new VisualBrush(PreviewResourceHost) { Stretch=Stretch.Fill }, null, new Rect(0,0,width,height));
            if(selectedResource is "BadgeBackgroundBrush" or "HubAchievementsBackgroundBrush" or "ButtonBackgroundFocus")
            {
                var target=ExpertPreviewTarget.Matches(PreviewResourceHost,new HashSet<string>{selectedResource})
                    .FirstOrDefault(e=>ExpertPreviewTarget.GetScene(e)==scene&&ExpertPreviewTarget.Displayed(e,PreviewResourceHost));
                if(target!=null)
                {
                    var source=target.TransformToAncestor(PreviewResourceHost).TransformBounds(new Rect(0,0,target.ActualWidth,target.ActualHeight));
                    source.Inflate(12,12);source.Intersect(new Rect(0,0,width,height));
                    var scale=Math.Min(3,Math.Min(220/source.Width,140/source.Height));
                    var destination=new Rect(20,130,source.Width*scale,source.Height*scale);
                    var frame=destination;frame.Inflate(8,8);
                    context.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(14,22,29)),new System.Windows.Media.Pen(Brushes.SlateGray,1),frame,8,8);
                    var crop=new System.Windows.Media.Imaging.CroppedBitmap(snapshot,new Int32Rect((int)(source.X*2),(int)(source.Y*2),Math.Max(1,(int)(source.Width*2)),Math.Max(1,(int)(source.Height*2))));
                    context.DrawImage(crop,destination);
                    var caption=new FormattedText(Loc.Get("ExpertPreviewDetail"),System.Globalization.CultureInfo.CurrentCulture,System.Windows.FlowDirection.LeftToRight,AnikiVisualPackCreator.Infrastructure.UiFont.Regular,12,Brushes.White,1);
                    context.DrawText(caption,new Point(20,105));
                }
            }
            if(highlight&&selectedResource!=null)
            {
                context.PushClip(new RectangleGeometry(new Rect(0,0,width,height)));
                var pen=new System.Windows.Media.Pen(Brushes.Turquoise,2){DashStyle=new DashStyle(new double[]{3,2},0)};
                foreach(var element in ExpertPreviewTarget.Matches(PreviewResourceHost,ExpertPreviewTarget.AffectedKeys(xaml,selectedResource)))
                {
                    if(ExpertPreviewTarget.GetScene(element)!=scene||!ExpertPreviewTarget.Displayed(element,PreviewResourceHost))continue;
                    var bounds=element.TransformToAncestor(PreviewResourceHost).TransformBounds(new Rect(0,0,element.ActualWidth,element.ActualHeight));
                    bounds.Inflate(2,2);context.DrawRoundedRectangle(null,pen,bounds,5,5);
                }
                context.Pop();
            }
        }
        bitmap.Render(drawing); bitmap.Freeze();
        return bitmap;
    }

    private void RefreshPreview()
    {
        try
        {
            previousAutomaticXaml = AutomaticXaml();
            var plain = BuildPalette();
            plain.ExpertOverrides.Clear();
            plain.ExtraColors.Clear();
            extraDefaults = ExtraPaletteColors.Read(ColorPackGeneratorService.Generate(plain));
            RenderPalette(comparingPalette ? ColorPackPalette.Start : BuildPalette());
        }
        catch { }
        SyncInlinePicker();
        NotifyUi();
    }
    private void RenderPalette(ColorPackPalette palette)
    {
        var generated = ColorPackGeneratorService.Generate(palette);
        var dictionary = ParsePreviewResourceDictionary(generated);
        AddCurrentThemeSurfaces(dictionary);
        UpdateContrastWarning(dictionary);
        PreviewResourceHost.Resources.MergedDictionaries.Clear();
        PreviewResourceHost.Resources.MergedDictionaries.Add(dictionary);
    }

    private string contrastWarning = string.Empty;
    public string ContrastWarning
    {
        get => contrastWarning;
        private set
        {
            contrastWarning = value;
            OnPropertyChanged();
        }
    }

    // Mirrors Aniki Helper's SettingsPaletteResources. These brushes belong to the theme,
    // so they are injected into the preview only and never exported in colors.xaml.
    private static void AddCurrentThemeSurfaces(ResourceDictionary resources)
    {
        Color ReadColor(string key) => (Color)resources[key];
        Color Opaque(Color color) => Color.FromRgb(color.R, color.G, color.B);
        // Focus fill: a step lighter on dark colours, darker on light ones
        Color Lighten(Color color) => ThemePalette.IsLight(color) ? ThemePalette.Darker(color, 0.2) : Color.FromRgb(
            (byte)(color.R + (255 - color.R) * 0.06),
            (byte)(color.G + (255 - color.G) * 0.06),
            (byte)(color.B + (255 - color.B) * 0.06));

        var ownButtonText = resources.Contains("ActiveButtonForegroundBrush");
        ThemePalette.AddLegacyFallbacks(resources);
        // Focused buttons of the theme are written in this colour
        if (!ownButtonText) resources["ActiveButtonForegroundBrush"] = resources["GameImageSourceTabActiveForeground"];
        // The Helper supplies these fallbacks when an older palette is loaded.
        foreach(var key in new[]{"BadgeBackgroundBrush","ActiveButtonBackgroundBrush","OutgoingMessageBackgroundBrush","SocialVoiceVolumeBrush","SocialVoiceBorderBrush"})
            if(!resources.Contains(key))resources[key]=new SolidColorBrush(ReadColor("Accent"));

        if(!resources.Contains("CinematicOverlayTintBrush"))resources["CinematicOverlayTintBrush"]=new SolidColorBrush(ReadColor("SecondaryViewBackground_Mid"));
        if(!resources.Contains("PageDotsFocus"))resources["PageDotsFocus"]=Color.FromArgb(230,255,255,255);
        if(!resources.Contains("PageDotsBackground"))resources["PageDotsBackground"]=Color.FromArgb(102,255,255,255);
        // Status colors are independent of text colors, as in the current theme.
        foreach(var status in new[]{("StatusOnlineBrush","StatusOnlineColor","#FF4CD964"),("StatusInGameBrush","StatusInGameColor","#FF3DFF7A"),("StatusOfflineBrush","StatusOfflineColor","#FF474747")})
            if(!resources.Contains(status.Item1))resources[status.Item1]=new SolidColorBrush(resources.Contains(status.Item2)?ReadColor(status.Item2):(Color)ColorConverter.ConvertFromString(status.Item3));
        var row = Opaque(ReadColor("OverlayMenu_Mid"));
        var choice = Opaque(ReadColor("OverlayMenu_Bottom"));
        if (ThemePalette.IsLight(row) && !ThemePalette.IsLight(choice)) choice = ThemePalette.Darker(row, 0.05);
        resources["AnikiSettingsFlatRowBackground"] = new SolidColorBrush(row);
        resources["AnikiCardBaseBrush"] = new SolidColorBrush(row);
        resources["AnikiCardBannerBrush"] = new SolidColorBrush(row) { Opacity = 0.85 };
        resources["AnikiOverlayMid65Brush"] = new SolidColorBrush(ReadColor("OverlayMenu_Mid")) { Opacity = 0.65 };
        resources["AnikiSettingsFlatRowFocus"] = new SolidColorBrush(Lighten(row));
        resources["AnikiSettingsChoiceBackground"] = new SolidColorBrush(choice);
        resources["AnikiSettingsChoiceFocus"] = new SolidColorBrush(Lighten(choice));
        resources["AnikiSettingsFlatRowLine"] = new SolidColorBrush(ReadColor("TextColor")) { Opacity = 0.12 };
        // Defaults of the theme (Constants.xaml) for what only light palettes receive
        if (!resources.Contains("HubCardLabelBrush")) resources["HubCardLabelBrush"] = resources["TextHighlightBrush"];
        // Player card: always light text over its artwork
        var lightPalette = resources.Contains("ThemeIconTintBrush");
        var cardText = new SolidColorBrush(Color.FromRgb(0xF5, 0xF2, 0xEC));
        resources["PreviewPlayerTitleBrush"] = lightPalette ? cardText : resources["TextHubBannerCardTitleBrush"];
        resources["PreviewPlayerTextBrush"] = lightPalette ? cardText : resources["TextHubBannerCardBottomBrush"];
        resources["PreviewDarkTextBrush"] = new SolidColorBrush(ReadColor("TextColorDark"));
    }

    private void UpdateContrastWarning(ResourceDictionary resources)
    {
        var foreground = (Color)resources["TextColor"];
        var secondary = (Color)resources["TextSecondaryColor"];
        var row = ((SolidColorBrush)resources["AnikiSettingsFlatRowBackground"]).Color;
        var focus = ((SolidColorBrush)resources["AnikiSettingsFlatRowFocus"]).Color;
        var menuTop = (Color)resources["MenuBackground_Top"];
        var menuBottom = (Color)resources["MenuBackground_Bottom"];
        var page = (Color)resources["SecondaryViewBackground_Mid"];
        var highlight = (Color)resources["TextHighlight"];
        // Every pair of text and surface, named as in the palette
        var checks = new List<(string Text, string Surface, double Ratio)>();
        foreach (var (text, color) in new[] { ("ExpertPrimaryText", foreground), ("ExpertSecondaryText", secondary), ("ExpertHighlightText", highlight) })
            foreach (var (surface, background) in new[] { ("ExpertRowsBackground", row), ("ExpertRowsBackground", focus), ("ExpertPanelsBackground", menuTop), ("ExpertPanelsBackground", menuBottom), ("ExpertPagesBackground", page) })
                checks.Add((text, surface, ContrastRatio(color, background)));
        if (resources.Contains("ActiveButtonForegroundBrush") && resources.Contains("ActiveButtonBackgroundBrush") &&
            resources["ActiveButtonForegroundBrush"] is SolidColorBrush buttonText &&
            resources["ActiveButtonBackgroundBrush"] is SolidColorBrush buttonBackground)
            checks.Add(("ExpertActiveButtonForeground", "ExpertActiveButtons", ContrastRatio(buttonText.Color, buttonBackground.Color)));
        if (extraColors.ContainsKey("TopBar") && !comparingPalette)
        {
            var bar = ParseMediaColor(GetMasterColor("TopBar"));
            checks.Add(("ExpertPrimaryText", "ExpertTopBar", ContrastRatio(foreground, bar)));
            checks.Add(("ExpertHighlightText", "ExpertTopBar", ContrastRatio(highlight, bar)));
        }
        // Pills chosen apart from the cards and the highlighted text
        if ((extraColors.ContainsKey("PillBackground") || extraColors.ContainsKey("PillText")) && !comparingPalette)
            checks.Add(("ExpertPillText", "ExpertPillBackground", ContrastRatio(
                ParseMediaColor(GetMasterColor("PillText")), ParseMediaColor(GetMasterColor("PillBackground")))));
        // Highlighted texts are short and coloured: warn only when they are really hard to read
        checks.RemoveAll(check => check.Text == "ExpertHighlightText" && check.Ratio >= 3);
        var worst = checks.MinBy(check => check.Ratio);
        ContrastWarning = worst.Ratio < 4.5
            ? Loc.Format("ColorContrastWarning", Loc.Get(worst.Text), Loc.Get(worst.Surface), worst.Ratio.ToString("0.0", CultureInfo.CurrentCulture))
            : string.Empty;
    }

    private static double ContrastRatio(Color foreground, Color background)
    {
        // Composite text alpha over the surface before calculating relative luminance.
        var alpha = foreground.A / 255.0;
        var composite = Color.FromRgb(
            (byte)Math.Round(foreground.R * alpha + background.R * (1 - alpha)),
            (byte)Math.Round(foreground.G * alpha + background.G * (1 - alpha)),
            (byte)Math.Round(foreground.B * alpha + background.B * (1 - alpha)));
        static double Luminance(Color color)
        {
            static double Linear(byte value)
            {
                var channel = value / 255.0;
                return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }
        var text = Luminance(composite);
        var surface = Luminance(background);
        return (Math.Max(text, surface) + 0.05) / (Math.Min(text, surface) + 0.05);
    }

    private static ResourceDictionary ParsePreviewResourceDictionary(string xaml)
    {
        try
        {
            return XamlReader.Parse(xaml) as ResourceDictionary
                ?? throw new InvalidDataException(Loc.Get("CreatorInvalidGeneratedDictionary"));
        }
        catch
        {
            var document = XDocument.Parse(xaml, LoadOptions.PreserveWhitespace);
            var root = document.Root
                ?? throw new InvalidDataException(Loc.Get("CreatorMissingGeneratedRoot"));

            root.Elements()
                .Where(element =>
                    string.Equals(element.Name.LocalName, "Style", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(element.Name.LocalName, "Int32", StringComparison.OrdinalIgnoreCase))
                .Remove();

            var previewXaml = document.ToString(SaveOptions.DisableFormatting);
            return XamlReader.Parse(previewXaml) as ResourceDictionary
                ?? throw new InvalidDataException(Loc.Get("CreatorInvalidPreviewDictionary"));
        }
    }

    private static Dictionary<string, string> ReadGeneratedColors(string xaml)
    {
        var document = XDocument.Parse(xaml);
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return document.Descendants(presentation + "Color")
            .Select(element => new
            {
                Key = element.Attribute(x + "Key")?.Value,
                Value = element.Value.Trim()
            })
            .Where(item => !string.IsNullOrWhiteSpace(item.Key))
            .ToDictionary(item => item.Key!, item => item.Value, StringComparer.OrdinalIgnoreCase);
    }

    private static Brush Solid(IReadOnlyDictionary<string, string> colors, string key, string fallback)
    {
        var value = colors.TryGetValue(key, out var found) ? found : fallback;
        var brush = new SolidColorBrush(ParseMediaColor(value));
        brush.Freeze();
        return brush;
    }

    private static Brush Gradient(
        IReadOnlyDictionary<string, string> colors,
        string firstKey,
        string secondKey,
        string firstFallback,
        string secondFallback,
        double angle = 90.0)
    {
        var first = colors.TryGetValue(firstKey, out var firstValue) ? firstValue : firstFallback;
        var second = colors.TryGetValue(secondKey, out var secondValue) ? secondValue : secondFallback;
        var brush = new LinearGradientBrush(ParseMediaColor(first), ParseMediaColor(second), angle);
        brush.Freeze();
        return brush;
    }

    private static Brush BrushFromMaster(string value, string fallback)
    {
        var selected = ColorPackGeneratorService.IsValidMasterColor(value) ? value : fallback;
        var brush = new SolidColorBrush(ParseMediaColor(selected));
        brush.Freeze();
        return brush;
    }

    private static Color ParseMediaColor(string value)
    {
        return (Color)ColorConverter.ConvertFromString(value)!;
    }

    private void NotifyPreviewProperties()
    {
        OnPropertyChanged(nameof(PreviewBackgroundBrush));
        OnPropertyChanged(nameof(PreviewSurfaceBrush));
        OnPropertyChanged(nameof(PreviewTopBarBrush));
        OnPropertyChanged(nameof(PreviewBottomBarBrush));
        OnPropertyChanged(nameof(PreviewFocusBrush));
        OnPropertyChanged(nameof(PreviewPlayBrush));
        OnPropertyChanged(nameof(PreviewTextBrush));
        OnPropertyChanged(nameof(PreviewSecondaryTextBrush));
        OnPropertyChanged(nameof(PreviewHighlightTextBrush));
        OnPropertyChanged(nameof(PreviewBorderBrush));
        OnPropertyChanged(nameof(PreviewAccentBrush));
        OnPropertyChanged(nameof(PreviewProgressBackgroundBrush));
        OnPropertyChanged(nameof(PreviewNotificationBrush));
        OnPropertyChanged(nameof(PreviewNotificationBorderBrush));
    }

    // Null: the colour follows the palette again
    private void SetExtraColor(string key, string? value)
    {
        extraColors.TryGetValue(key, out var before);
        if (string.Equals(before, value, StringComparison.OrdinalIgnoreCase)) return;
        RememberPalette();
        if (value == null) extraColors.Remove(key);
        else extraColors[key] = ColorPackGeneratorService.NormalizeMasterColor(value);
        comparingPalette = false;
        MarkDirty();
        if (!CurrentColorsAreValid()) return;
        ReconcileExpertOverrides();
        RefreshPreview();
        StatusText = Loc.Get("ColorStatusPaletteUpdated");
    }

    private string GetMasterColor(string key) => key switch
    {
        _ when ExtraPaletteColors.Contains(key) => extraColors.TryGetValue(key, out var chosen) ? chosen : extraDefaults.GetValueOrDefault(key, "#000000"),
        "Badges" => Badges,
        "ActiveButtons" => ActiveButtons,
        "ActiveButtonText" => ActiveButtonText,
        "OutgoingMessages" => OutgoingMessages,
        "PrimaryAccent" => PrimaryAccent,
        "SecondaryAccent" => SecondaryAccent,
        "Focus" => FocusColor,
        "ActionButtons" => ActionButtonsColor,
        "Progress" => ProgressColor,
        "Background" => BackgroundColor,
        "Bars" => BarsColor,
        "Menus" => MenusColor,
        "CinematicOverlay" => CinematicOverlayColor,
        "MenuHeader" => MenuHeaderColor,
        "Cards" => CardsColor,
        "Border" => BorderColor,
        "Notifications" => NotificationsColor,
        "PrimaryText" => PrimaryText,
        "SecondaryText" => SecondaryText,
        "HighlightText" => HighlightText,
        _ => ColorPackPalette.DefaultPrimaryAccent
    };

    // Automatic value for the colours that can follow the main ones, original palette for the others
    private string GetDefaultColor(string key) => ExtraPaletteColors.Contains(key) ? extraDefaults.GetValueOrDefault(key, "#000000") : AutomaticPalette.Supports(key) && MainColorsAreValid()
        ? AutomaticPalette.Compute(key, GetMasterColor) : AutomaticPalette.Default(key);

    private bool MainColorsAreValid() => PaletteKeys.Where(key => !AutomaticPalette.Supports(key))
        .All(key => ColorPackGeneratorService.IsValidMasterColor(GetMasterColor(key)));

    private void SetMasterColor(string key, string value)
    {
        if (ExtraPaletteColors.Contains(key)) { SetExtraColor(key, value); return; }
        switch (key)
        {
            case "Badges": Badges = value; break;
            case "ActiveButtons": ActiveButtons = value; break;
            case "ActiveButtonText": ActiveButtonText = value; break;
            case "OutgoingMessages": OutgoingMessages = value; break;
            case "PrimaryAccent": PrimaryAccent = value; break;
            case "SecondaryAccent": SecondaryAccent = value; break;
            case "Focus": FocusColor = value; break;
            case "ActionButtons": ActionButtonsColor = value; break;
            case "Progress": ProgressColor = value; break;
            case "Background": BackgroundColor = value; break;
            case "Bars": BarsColor = value; break;
            case "Menus": MenusColor = value; break;
            case "CinematicOverlay": CinematicOverlayColor = value; break;
            case "MenuHeader": MenuHeaderColor = value; break;
            case "Cards": CardsColor = value; break;
            case "Border": BorderColor = value; break;
            case "Notifications": NotificationsColor = value; break;
            case "PrimaryText": PrimaryText = value; break;
            case "SecondaryText": SecondaryText = value; break;
            case "HighlightText": HighlightText = value; break;
        }
    }

    private void MetadataTextChanged(object sender, TextChangedEventArgs e)
    {
        if (ReferenceEquals(sender, DescriptionTextBox) && DescriptionTextBox.Text.Length > 160)
        {
            var caretIndex = DescriptionTextBox.CaretIndex;
            DescriptionTextBox.Text = DescriptionTextBox.Text[..160];
            DescriptionTextBox.CaretIndex = Math.Min(caretIndex, 160);
        }

        RefreshPackIdUi();
        MarkDirty();
    }

    private void EnsurePackId()
    {
        if (!string.IsNullOrWhiteSpace(currentPackId))
        {
            return;
        }

        currentPackId = CreatePackId(PackNameTextBox.Text);
        MarkDirty();
    }

    private static string CreatePackId(string packName)
    {
        var normalized = (packName ?? string.Empty)
            .Trim()
            .ToLowerInvariant()
            .Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();

        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var isAsciiLetter = character is >= 'a' and <= 'z';
            var isDigit = character is >= '0' and <= '9';
            if (isAsciiLetter || isDigit)
            {
                builder.Append(character);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        if (string.IsNullOrWhiteSpace(slug))
        {
            slug = "custom-color-pack";
        }

        var suffix = Guid.NewGuid().ToString("N")[..8];
        return $"{slug}-{suffix}";
    }

    private static bool IsValidPackVersion(string version)
    {
        return Regex.IsMatch(
            version.Trim(),
            @"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$");
    }

    private static string MakeSafeFileName(string value)
    {
        var result = string.IsNullOrWhiteSpace(value) ? "ColorPack" : value.Trim();
        foreach (var character in Path.GetInvalidFileNameChars())
        {
            result = result.Replace(character, '_');
        }

        return string.IsNullOrWhiteSpace(result) ? "ColorPack" : result;
    }

    private bool ConfirmDiscardChanges()
    {
        if (!isDirty)
        {
            return true;
        }

        var result = CreatorDialog.Show(
            OwnerWindow,
            Loc.Get("UnsavedChangesMessage"),
            Loc.Get("UnsavedChangesTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        return result == MessageBoxResult.Yes;
    }

    private void MarkDirty()
    {
        if (!suppressDirtyState)
        {
            isDirty = true;
            (OwnerWindow as PackCreatorWindow)?.ScheduleRecoveryDraft(".acpc", WriteProject);
        }
        NotifyUi();
    }

    private void ShowError(string message, Exception exception)
    {
        StatusText = message + " " + exception.Message;
        CreatorDialog.Show(
            OwnerWindow,
            message + "\n\n" + exception.Message,
            "Aniki Pack Creator",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    public bool HasUnsavedChanges => isDirty;

    public bool ConfirmClose() => ConfirmDiscardChanges();
    public void Deactivate() { }
    public void OnHostClosed() { }

    private Window OwnerWindow => Window.GetWindow(this)
        ?? Application.Current.MainWindow
        ?? throw new InvalidOperationException(Loc.Get("CreatorHostMissing"));

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    internal string? CommunityCoverPath => communityPreviewPath;

    private void UsePreviewAsCoverClick(object sender, RoutedEventArgs e)
    {
        if (OwnerWindow is not PackCreatorWindow shell || ((Viewbox)PreviewResourceHost.Child).Child is not FrameworkElement scene)
            return;

        try
        {
            FinishPickerGesture();
            var cover = CommunityPreviewService.RenderSceneCover(scene);
            SetCommunityPreview(shell.StoreCommunityCover(cover), generated: true);
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorCommunityPreview"), exception);
        }
        finally
        {
            shell.QueueClipboardCleanup();
        }
    }

    private void ChooseCommunityPreviewClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogSelectCommunityPreview"),
            Filter = Loc.Get("FilterCommunityPreview")
        };

        if (dialog.ShowDialog(OwnerWindow) != true)
        {
            return;
        }

        SetCommunityPreview(dialog.FileName);
    }

    private void SetCommunityPreview(string path, bool generated = false)
    {
        try
        {
            CommunityPreviewService.ValidatePreviewFile(path);
            var previewWarnings = MediaQualityService.GetImageWarnings(path);
            if (previewWarnings.Count > 0)
            {
                CreatorDialog.Show(
                    OwnerWindow,
                    string.Join(Environment.NewLine, previewWarnings.Select(warning => $"• {warning}")),
                    Loc.Get("ValidationWarningsTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            communityPreviewPath = path;
            RefreshCommunityPreviewUi();
            MarkDirty();
            if (generated) CreatorDialog.ShowCommunityPreviewCreated(OwnerWindow);
            (OwnerWindow as PackCreatorWindow)?.QueueClipboardCleanup();
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorCommunityPreview"), exception);
        }
    }

    private void ClearCommunityPreviewClick(object sender, RoutedEventArgs e)
    {
        communityPreviewPath = null;
        RefreshCommunityPreviewUi();
        MarkDirty();
        (OwnerWindow as PackCreatorWindow)?.QueueClipboardCleanup();
    }

    private void RefreshCommunityPreviewUi()
    {
        // Resolve the newly-added preview controls through the XAML namescope instead of
        // relying on fields generated by the WPF markup compiler. This keeps the code
        // stable during the temporary _wpftmp compilation pass used by MSBuild.
        var previewImage = FindName("CommunityPreviewImage") as System.Windows.Controls.Image;
        var previewFileText = FindName("CommunityPreviewFileText") as TextBlock;
        var clearPreviewButton = FindName("ClearCommunityPreviewButton") as Button;

        if (previewImage is null || previewFileText is null || clearPreviewButton is null)
        {
            return;
        }

        previewImage.Source = CommunityPreviewService.LoadPreviewBitmap(communityPreviewPath, 420);
        previewFileText.Text = string.IsNullOrWhiteSpace(communityPreviewPath)
            ? Loc.Get("CommunityPreviewNone")
            : VisualPackClipboardImages.IsClipboardImage(communityPreviewPath)
                ? Loc.Get("CommunityPreviewFromScene")
                : Path.GetFileName(communityPreviewPath);
        previewFileText.ToolTip = null;
        clearPreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(communityPreviewPath);
        RefreshPackIdUi();
    }

    private void RefreshPackIdUi()
    {
        var value = FindName("PackIdValueTextBlock") as TextBlock;
        if (value is not null)
        {
            value.Text = string.IsNullOrWhiteSpace(currentPackId) ? Loc.Get("PackIdPending") : currentPackId;
        }
    }

    private void NormalizeMetadataFields()
    {
        PackNameTextBox.Text = PackValidationService.NormalizeText(PackNameTextBox.Text);
        AuthorTextBox.Text = PackValidationService.NormalizeText(AuthorTextBox.Text);
        VersionTextBox.Text = PackValidationService.NormalizeText(VersionTextBox.Text);
        DescriptionTextBox.Text = PackValidationService.NormalizeText(DescriptionTextBox.Text);
    }

    internal void LoadRestoredProjectFromComplete(string projectPath)
    {
        var document = ColorPackProjectService.Load(projectPath);
        suppressDirtyState = true;
        try
        {
            currentPackId = string.IsNullOrWhiteSpace(document.PackId) ? CreatePackId(document.PackName) : document.PackId.Trim();
            currentProjectPath = projectPath;
            PackNameTextBox.Text = document.PackName;
            AuthorTextBox.Text = document.Author;
            VersionTextBox.Text = document.Version;
            DescriptionTextBox.Text = document.Description;
            communityPreviewPath = document.CommunityPreviewPath;
            RefreshCommunityPreviewUi();
            RefreshPackIdUi();
            Badges = document.Badges;
            ActiveButtons = document.ActiveButtons;
            ActiveButtonText = document.ActiveButtonText;
            OutgoingMessages = document.OutgoingMessages;
            expertOverrides = new(document.ExpertOverrides); extraColors = new(document.ExtraColors); previousAutomaticXaml = null;
            PrimaryAccent = document.PrimaryAccent;
            SecondaryAccent = document.SecondaryAccent;
            FocusColor = document.Focus;
            ActionButtonsColor = document.ActionButtons;
            ProgressColor = document.Progress;
            BackgroundColor = document.Background;
            BarsColor = document.Bars;
            MenusColor = document.Menus;
            CinematicOverlayColor = document.CinematicOverlay;
            MenuHeaderColor = document.MenuHeader;
            CardsColor = document.Cards;
            BorderColor = document.Border;
            NotificationsColor = document.Notifications;
            PrimaryText = document.PrimaryText;
            SecondaryText = document.SecondaryText;
            HighlightText = document.HighlightText;
            automaticColors = new(document.AutomaticColors);
            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".acpc");
            ResetProjectUi();
            RefreshPreview();
            StatusText = Loc.Format("StatusProjectRestored", Path.GetFileName(projectPath));
        }
        finally { suppressDirtyState = false; }
    }

    private void RestoreFromZipClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges()) return;
        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogRestoreColorZip"),
            Filter = Loc.Get("FilterColorPackZip"),
            CheckFileExists = true
        };
        if (dialog.ShowDialog(OwnerWindow) != true) return;
        try
        {
            var restorePath = dialog.FileName;
            var restored = PackRestorePrompt.Run(OwnerWindow, restorePath, PackArchiveKind.Color);
            if (restored is null) return;
            LoadRestoredProjectFromComplete(restored.ProjectPath);
            if (!restored.Reused) CreatorDialog.Show(OwnerWindow,
                Loc.Format("RestoreProjectSuccessMessage", restored.RestoreDirectory),
                Loc.Get("RestoreSuccessTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception exception) { ShowError(Loc.Get("ErrorProjectRestore"), exception); }
    }

    private bool ValidateCommunity(PackValidationOperation operation)
    {
        var result = PackValidationService.ValidateCommon(PackArchiveKind.Color,
            currentPackId, PackNameTextBox.Text, AuthorTextBox.Text,
            VersionTextBox.Text, DescriptionTextBox.Text, communityPreviewPath, operation);
        if (result.IsValid) return true;
        CreatorDialog.Show(OwnerWindow, PackValidationService.FormatErrors(result),
            Loc.Get(operation == PackValidationOperation.Publish
                ? "ValidationPublishBlockedTitle" : "ValidationExportBlockedTitle"),
            MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }
    public bool ContentReady => CurrentColorsAreValid();
    public string ProjectDisplayName => (string.IsNullOrWhiteSpace(currentProjectPath)
        ? Loc.Get("VisualUntitledProject") : Path.GetFileNameWithoutExtension(currentProjectPath)) + (isDirty ? " *" : "");
    private void GoToIncompletePalette()
    {
        ShowStep(false);
        PackChecklistEntry.FocusField(PaletteRows.Children.OfType<Button>()
            .FirstOrDefault(row => Equals(row.Tag, selectedPreviewFamilyKey)));
    }

    public IEnumerable<PackChecklistEntry> ExportChecklist
    {
        get
        {
            yield return new(Loc.Get("ColorStudioPalette"), ContentReady, Loc.Get("ColorValidationIncompleteTitle"),
                GoToIncompletePalette);
            yield return new(Loc.Get("VisualRequiredName"), !string.IsNullOrWhiteSpace(PackNameTextBox?.Text), Loc.Get("ValidationPackNameRequired"),
                () => PackChecklistEntry.FocusField(PackNameTextBox));
            yield return new(Loc.Get("VisualRequiredAuthor"), !string.IsNullOrWhiteSpace(AuthorTextBox?.Text), Loc.Get("ValidationAuthorRequired"),
                () => PackChecklistEntry.FocusField(AuthorTextBox));
            yield return new(Loc.Get("VisualRequiredVersion"), PackValidationService.IsValidVersion(VersionTextBox?.Text), Loc.Get("ValidationInvalidVersion"),
                () => PackChecklistEntry.FocusField(VersionTextBox));
            yield return new(Loc.Get("AudioDescriptionRequired"), !string.IsNullOrWhiteSpace(DescriptionTextBox?.Text) && DescriptionTextBox.Text.Length <= 160, Loc.Get("ValidationDescriptionRequired"),
                () => PackChecklistEntry.FocusField(DescriptionTextBox));
            yield return new(Loc.Get("CommunityPreviewTitle"), !string.IsNullOrWhiteSpace(communityPreviewPath) && File.Exists(communityPreviewPath), Loc.Get("ValidationPreviewRequired"),
                () => ChooseCommunityPreviewClick(this, new RoutedEventArgs()));
        }
    }
    public IEnumerable<string> ExportMissingDetails => ExportChecklist.Where(item => !item.Ready).Select(item => item.Error);
    public bool ExportDetailsReady => ExportChecklist.All(item => item.Ready);
    private void NotifyUi()
    {
        foreach (var name in new[] { nameof(ContentReady), nameof(ProjectDisplayName), nameof(ExportChecklist), nameof(ExportMissingDetails), nameof(ExportDetailsReady), nameof(CanUndoPalette), nameof(CanRedoPalette), nameof(ComparePaletteText), nameof(IsOriginalPalettePreview), nameof(SelectedPaletteHex), nameof(ModifiedColorCountText) }) OnPropertyChanged(name);
        UpdatePickerIndicators();
    }
    private void ResetProjectUi()
    {
        paletteUndo.Clear(); paletteRedo.Clear(); comparingPalette = false; ShowStep(false); NotifyUi();
    }
    private void ShowStep(bool export)
    {
        var next = export && ContentReady;
        if (exportStep != next) WorkspaceScroll.ScrollToTop();
        exportStep = next;
        ContentWorkspace.Visibility = exportStep ? Visibility.Collapsed : Visibility.Visible;
        ExportWorkspace.Visibility = exportStep ? Visibility.Visible : Visibility.Collapsed;
        ContentStep.SetResourceReference(StyleProperty, exportStep ? "VisualStepComplete" : "VisualStepActive");
        ExportStep.SetResourceReference(StyleProperty, exportStep ? "VisualStepActive" : "VisualStep");
        NotifyUi();
    }
    private void ChangeStep(object sender, RoutedEventArgs e) => ShowStep(sender is FrameworkElement { Tag: "Export" });
    private static string? DroppedPreview(IDataObject data) => data.GetDataPresent(DataFormats.FileDrop)
        && data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && File.Exists(files[0])
        && new[] { ".jpg", ".jpeg", ".png" }.Contains(Path.GetExtension(files[0]), StringComparer.OrdinalIgnoreCase) ? files[0] : null;
    private void CommunityPreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedPreview(e.Data) is null ? DragDropEffects.None : DragDropEffects.Copy; e.Handled = true;
    }
    private void CommunityPreviewDrop(object sender, DragEventArgs e)
    {
        if (DroppedPreview(e.Data) is string path) SetCommunityPreview(path); e.Handled = true;
    }
    private void ToggleProjectMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.PlacementTarget = button;
        menu.CustomPopupPlacementCallback = (popupSize, targetSize, offset) => new[]
        {
            new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width, targetSize.Height + 5), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal),
            new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width, -popupSize.Height - 5), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)
        };
        menu.IsOpen = !menu.IsOpen;
    }

    private void SaveProjectAsClick(object sender, RoutedEventArgs e) => SaveProject(true);
    private void ProjectKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.S && InlineHex.IsKeyboardFocusWithin) CommitPickerHex();
            switch (e.Key)
            {
                case Key.N: NewProjectClick(this, new RoutedEventArgs()); break;
                case Key.O: OpenProjectClick(this, new RoutedEventArgs()); break;
                case Key.S: SaveProject(false); break;
                default: return;
            }
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.S)
        {
            if (InlineHex.IsKeyboardFocusWithin) CommitPickerHex();
            SaveProject(true);
            e.Handled = true;
        }
    }


    internal bool HasCompleteDraft => PaletteKeys.Any(ColorIsModified) || extraColors.Count > 0 || expertOverrides.Count > 0;
    internal string? CompleteDraftId => currentPackId;

    internal CompletePackDraft? CaptureCompleteDraft(bool allowEmpty = false)
    {
        if (!allowEmpty && !HasCompleteDraft) return null;
        EnsurePackId();
        RefreshPackIdUi();
        return new CompletePackDraft
        {
            Kind = PackArchiveKind.Color, Id = currentPackId!, Name = PackNameTextBox.Text.Trim(),
            Author = AuthorTextBox.Text.Trim(), Version = VersionTextBox.Text.Trim(),
            Description = DescriptionTextBox.Text.Trim(), PreviewPath = communityPreviewPath,
            Palette = new ColorPackPalette
            {
                Badges = Badges,
                ActiveButtons = ActiveButtons,
                ActiveButtonText = ActiveButtonText,
                OutgoingMessages = OutgoingMessages,
                PrimaryAccent = PrimaryAccent,
                SecondaryAccent = SecondaryAccent,
                Focus = FocusColor,
                ActionButtons = ActionButtonsColor,
                Progress = ProgressColor,
                Background = BackgroundColor,
                Bars = BarsColor,
                Menus = MenusColor,
                CinematicOverlay = CinematicOverlayColor,
                MenuHeader = MenuHeaderColor,
                Cards = CardsColor,
                Border = BorderColor,
                Notifications = NotificationsColor,
                PrimaryText = PrimaryText,
                SecondaryText = SecondaryText,
                HighlightText = HighlightText,
                ExpertOverrides = new(expertOverrides),
                AutomaticColors = PaletteKeys.Where(automaticColors.Contains).ToList(),
                ExtraColors = new(extraColors)
            }
        };
    }

    internal void ShowCompleteDraftStep(bool metadata) => ShowStep(metadata);

    internal void LoadCompleteDraft(string path)
    {
        LoadRestoredProjectFromComplete(path);
        currentProjectPath = null;
        MarkDirty();
    }
}
