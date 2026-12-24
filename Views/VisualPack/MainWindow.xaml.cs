using System.Windows.Data;
using AnikiVisualPackCreator.Models;
using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using Microsoft.Win32;
using System.Diagnostics;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AnikiVisualPackCreator;

public partial class MainWindow : UserControl, INotifyPropertyChanged
{

    private const double MaxViewsColumnWidth = 560;
    private static readonly string ViewsColumnWidthFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AnikiPackCreator", "RefonteTest", "visual-column-width.txt");
    private double preferredViewsColumnWidth = LoadViewsColumnWidth();

    private readonly DispatcherTimer previewTimer;
    private readonly VisualPackClipboardImages clipboardImages = new();
    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    private string currentVisualStep = "Content";
    private string? cachedSourcePath;
    private BitmapSource? cachedSourceBitmap;
    private string? cachedHomeProfileCardKey;
    private BitmapSource? cachedHomeProfileCard;
    private VisualPackAssetState? selectedAsset;
    private BitmapSource? previewBitmap;
    private BitmapSource? previewOverlayBitmap;
    private bool showUiPreview = true;
    private string statusText = Loc.Get("StatusSelectOrDrop");
    private string? currentProjectPath;
    private string? CurrentProjectPath
    {
        get => currentProjectPath;
        set
        {
            currentProjectPath = value;
            OnPropertyChanged(nameof(ProjectDisplayName));
        }
    }
    private string? communityPreviewPath;
    private string currentPackId = string.Empty;
    private bool isDraggingPreview;
    private Point dragStartPoint;
    private double dragStartPanX;
    private double dragStartPanY;
    private bool suppressDirtyState = true;
    private bool isDirty;
    private bool IsDirty
    {
        get => isDirty;
        set
        {
            if (isDirty == value) return;
            isDirty = value;
            OnPropertyChanged(nameof(ProjectDisplayName));
        }
    }

    public string ProjectDisplayName => (string.IsNullOrWhiteSpace(CurrentProjectPath)
        ? Loc.Get("VisualUntitledProject") : Path.GetFileNameWithoutExtension(CurrentProjectPath))
        + (IsDirty ? " *" : string.Empty);

    public MainWindow()
    {
        statusTimer.Tick += (_, _) =>
        {
            statusTimer.Stop();
            statusText = string.Empty;
            OnPropertyChanged(nameof(StatusText));
        };
        InitializeComponent();
        AdaptivePackLayout.Attach(this, WorkspaceScroll, ProjectSteps, ProjectNameLabel, ExportPreviewPanel, compact =>
        {
            ViewsPanel.Height = compact ? 310 : double.NaN;
            PreviewHost.Height = compact ? 310 : double.NaN;
            AdaptivePackLayout.PlaceBelow(PreviewActions, compact, 1, 2);
        },
        (ContentWorkspace, [ViewsPanel, ImageEditorPanel, ImageSettingsPanel]),
        (ReviewWorkspace, [ReviewMainPanel, ReviewSidebar]),
        (ExportWorkspace, [ExportMainPanel, ExportSidebar]));
        Loaded += (_, _) => { if (!string.IsNullOrEmpty(statusText)) statusTimer.Start(); };
        Unloaded += (_, _) => statusTimer.Stop();
        ShowVisualStep("Content");
        UpdatePreviewModeButtons();
        Loaded += (_, _) => { RefreshCommunityPreviewUi(); RefreshPackIdUi(); };
        Assets = new ObservableCollection<VisualPackAssetState>(
            VisualPackAssetDefinition.All.Select(definition => new VisualPackAssetState(definition)));

        foreach (var asset in Assets)
        {
            asset.PropertyChanged += AssetPropertyChanged;
        }

        previewTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(70)
        };
        previewTimer.Tick += (_, _) =>
        {
            previewTimer.Stop();
            UpdatePreview();
        };

        DataContext = this;
        SelectedAsset = Assets.FirstOrDefault();
        suppressDirtyState = false;
        IsDirty = false;
        Loaded += (_, _) =>
        {
            UpdateViewsColumnWidth(ContentWorkspace.ActualWidth);
            UpdatePreviewViewportSize();
            UpdatePreview();
        };
    }

    public ObservableCollection<VisualPackAssetState> Assets { get; }

    public IEnumerable<VisualPackAssetState> MissingRequiredAssets =>
        Assets.Where(asset => !asset.Definition.Optional && !asset.IsReady);

    public bool RequiredViewsReady => !MissingRequiredAssets.Any();
    public bool HasTestImages => Assets.Any(asset => asset.IsReady);

    public bool AllViewsReady => Assets.All(asset => asset.IsReady);

    public double ViewsProgressFraction => Assets.Count == 0 ? 1 : Assets.Count(asset => asset.IsReady) / (double)Assets.Count;

    public string ViewsProgress => Loc.Format("RedesignProgress", Assets.Count(asset => asset.IsReady), Assets.Count);

    public BitmapSource? SourceThumbnail => SelectedAsset?.IsReady == true
        && string.Equals(SelectedAsset.SourcePath, cachedSourcePath, StringComparison.OrdinalIgnoreCase)
        ? cachedSourceBitmap : null;

    public string SourceDimensionsText => SourceThumbnail is BitmapSource source
        ? $"{source.PixelWidth} × {source.PixelHeight} px"
        : string.Empty;

    public bool SourceWillUpscale => SourceThumbnail is BitmapSource source && SelectedAsset is { } asset
        && Math.Max(asset.Definition.Width / (double)source.PixelWidth,
                    asset.Definition.Height / (double)source.PixelHeight) * asset.Zoom > 1.0001
        && !(asset.IsFinalAsset && Math.Abs(asset.Zoom - 1.0) < 0.0001
             && Math.Abs(asset.PanX) < 0.0001 && Math.Abs(asset.PanY) < 0.0001 && !asset.FlipHorizontal);

    public IEnumerable<string> ExportMissingDetails
    {
        get
        {
            if (string.IsNullOrWhiteSpace(PackNameTextBox?.Text))
                yield return Loc.Get("ValidationPackNameRequired");
            if (string.IsNullOrWhiteSpace(AuthorTextBox?.Text))
                yield return Loc.Get("ValidationAuthorRequired");
            if (string.IsNullOrWhiteSpace(VersionTextBox?.Text))
                yield return Loc.Get("ValidationVersionRequired");
            else if (!PackValidationService.IsValidVersion(VersionTextBox.Text))
                yield return Loc.Get("ValidationInvalidVersion");
            if (string.IsNullOrWhiteSpace(DescriptionTextBox?.Text))
                yield return Loc.Get("ValidationDescriptionRequired");
            else if (DescriptionTextBox.Text.Length > 160)
                yield return Loc.Get("ValidationDescriptionTooLong");
            if (string.IsNullOrWhiteSpace(communityPreviewPath) || !File.Exists(communityPreviewPath))
                yield return Loc.Get("ValidationPreviewRequired");
        }
    }

    public bool ExportDetailsReady => RequiredViewsReady && !ExportMissingDetails.Any();

    public IEnumerable<PackChecklistEntry> MissingAssetChecklist => Assets.Where(asset => !asset.IsReady).Select(asset =>
        new PackChecklistEntry(asset.DisplayName, false, string.Empty, () => GoToAsset(asset)));

    public IEnumerable<PackChecklistEntry> ExportChecklist
    {
        get
        {
            yield return new(Loc.Get("VisualRequiredName"), !string.IsNullOrWhiteSpace(PackNameTextBox?.Text),
                string.Empty, () => PackChecklistEntry.FocusField(PackNameTextBox));
            yield return new(Loc.Get("VisualRequiredAuthor"), !string.IsNullOrWhiteSpace(AuthorTextBox?.Text),
                string.Empty, () => PackChecklistEntry.FocusField(AuthorTextBox));
            yield return new(Loc.Get("VisualRequiredVersion"), !string.IsNullOrWhiteSpace(VersionTextBox?.Text)
                && PackValidationService.IsValidVersion(VersionTextBox.Text),
                string.Empty, () => PackChecklistEntry.FocusField(VersionTextBox));
            yield return new(Loc.Get("Description"), !string.IsNullOrWhiteSpace(DescriptionTextBox?.Text)
                && DescriptionTextBox.Text.Length <= 160,
                string.Empty, () => PackChecklistEntry.FocusField(DescriptionTextBox));
            yield return new(Loc.Get("CommunityPreviewTitle"), !string.IsNullOrWhiteSpace(communityPreviewPath)
                && File.Exists(communityPreviewPath),
                string.Empty, () => ChooseCommunityPreviewClick(this, new RoutedEventArgs()));
        }
    }

    private void ToggleVisualProjectMenu(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
            {
                var x = targetSize.Width - popupSize.Width;
                return new[]
                {
                    new System.Windows.Controls.Primitives.CustomPopupPlacement(
                        new System.Windows.Point(x, targetSize.Height + 5),
                        System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal),
                    new System.Windows.Controls.Primitives.CustomPopupPlacement(
                        new System.Windows.Point(x, -popupSize.Height - 5),
                        System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)
                };
            };
            menu.IsOpen = !menu.IsOpen;
        }
    }

    private void UpdatePreviewModeButtons()
    {
        ThemePreviewButton.SetResourceReference(StyleProperty, ShowUiPreview ? "VisualPrimary" : "VisualAction");
        ImagePreviewButton.SetResourceReference(StyleProperty, ShowUiPreview ? "VisualAction" : "VisualPrimary");
    }

    private void ChangePreviewMode(object sender, RoutedEventArgs e)
    {
        ShowUiPreview = sender is FrameworkElement { Tag: "Theme" };
        UpdatePreviewModeButtons();
    }

    private void ChangeVisualStep(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string step })
        {
            if (step == "BackReview") step = "Review";
            ShowVisualStep(step == "Export" && !RequiredViewsReady ? "Review" : step);
        }
    }

    private void ShowVisualStep(string step)
    {
        if (currentVisualStep != step) WorkspaceScroll.ScrollToTop();
        currentVisualStep = step;
        if (step == "Review")
        {
            foreach (var asset in Assets) asset.RefreshReviewThumbnail();
        }
        if (step == "Export")
        {
            RefreshPackIdUi();
        }
        ContentWorkspace.Visibility = step == "Content" ? Visibility.Visible : Visibility.Collapsed;
        ReviewWorkspace.Visibility = step == "Review" ? Visibility.Visible : Visibility.Collapsed;
        ExportWorkspace.Visibility = step == "Export" ? Visibility.Visible : Visibility.Collapsed;
        UpdateStepStyles();
    }

    private void UpdateStepStyles()
    {
        var step = currentVisualStep;
        var ready = Assets is not null && RequiredViewsReady;
        ContentStep.SetResourceReference(StyleProperty, step == "Content" ? "VisualStepActive" : ready ? "VisualStepComplete" : "VisualStep");
        ReviewStep.SetResourceReference(StyleProperty, step == "Review" ? "VisualStepActive" : step == "Export" && ready ? "VisualStepComplete" : "VisualStep");
        ExportStep.SetResourceReference(StyleProperty, step == "Export" ? "VisualStepActive" : "VisualStep");
    }

    private void GoToMissingAssetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: VisualPackAssetState asset })
            GoToAsset(asset);
    }

    private void GoToAsset(VisualPackAssetState asset)
    {
        ShowVisualStep("Content");
        SelectedAsset = asset;
        AssetList.ScrollIntoView(asset);
        AssetList.UpdateLayout();
        if (AssetList.ItemContainerGenerator.ContainerFromItem(asset) is FrameworkElement row)
            row.Focus();
        else
            AssetList.Focus();
    }

    public VisualPackAssetState? SelectedAsset
    {
        get => selectedAsset;
        set
        {
            if (ReferenceEquals(selectedAsset, value))
            {
                return;
            }

            selectedAsset = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanUsePreviewAsCover));
            UpdatePreviewOverlay();
            UpdatePreviewViewportSize();
            UpdatePreview();
        }
    }

    public BitmapSource? PreviewBitmap
    {
        get => previewBitmap;
        private set
        {
            previewBitmap = value;
            OnPropertyChanged();
        }
    }

    public BitmapSource? PreviewOverlayBitmap
    {
        get => previewOverlayBitmap;
        private set
        {
            previewOverlayBitmap = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasPreviewOverlay));
        }
    }

    public bool HasPreviewOverlay => PreviewOverlayBitmap is not null;

    public bool CanUsePreviewAsCover => ShowUiPreview &&
        SelectedAsset is { IsReady: true, FileName: "MainBackground.jpg" or "Welcome.jpg" };

    public bool ShowUiPreview
    {
        get => showUiPreview;
        set
        {
            if (showUiPreview == value)
            {
                return;
            }

            showUiPreview = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanUsePreviewAsCover));
            UpdatePreview();
        }
    }

    public string StatusText
    {
        get => statusText;
        private set
        {
            statusText = value;
            OnPropertyChanged();
            statusTimer.Stop();
            if (IsLoaded && !string.IsNullOrEmpty(value)) statusTimer.Start();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SelectImageClick(object sender, RoutedEventArgs e)
    {
        if (SelectedAsset is null)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = Loc.Format("DialogSelectSourceImage", SelectedAsset.DisplayName),
            Filter = Loc.Get("FilterImageFiles"),
            CheckFileExists = true
        };

        if (dialog.ShowDialog(OwnerWindow) == true)
        {
            SetSelectedSource(dialog.FileName);
        }
    }

    private void ClearImageClick(object sender, RoutedEventArgs e)
    {
        if (SelectedAsset is null)
        {
            return;
        }

        SelectedAsset.SourcePath = null;
        SelectedAsset.ResetCrop();
        ClearPreviewSourceCache();
        PreviewBitmap = null;
        StatusText = Loc.Format("StatusImageCleared", SelectedAsset.DisplayName);
    }

    private void FillMissingClick(object sender, RoutedEventArgs e)
    {
        if (SelectedAsset is null || !SelectedAsset.IsReady)
        {
            CreatorDialog.Show(
                OwnerWindow,
                Loc.Get("FillMissingSelectSource"),
                "Aniki Pack Creator",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var filledCount = 0;
        foreach (var asset in Assets.Where(asset => !asset.IsReady))
        {
            asset.SourcePath = SelectedAsset.SourcePath;
            asset.ResetCrop();
            filledCount++;
        }

        StatusText = filledCount == 0
            ? Loc.Get("StatusNoMissingSlots")
            : Loc.Format("StatusFilledMissingSlots", filledCount, SelectedAsset.SourceFileName);
    }

    private void ApplyImageToViewsClick(object sender, RoutedEventArgs e)
    {
        if (SelectedAsset is not { IsReady: true } source)
            return;

        var selection = VisualPackImageTargetsDialog.Choose(OwnerWindow, source,
            Assets.Where(asset => !ReferenceEquals(asset, source)));
        if (selection is not { } choice || !source.IsReady)
            return;

        foreach (var target in choice.Targets)
            target.ApplyImageFrom(source, choice.CopyCrop);

        StatusText = Loc.Get("VisualApplyImageDone");
    }

    private void ResetCropClick(object sender, RoutedEventArgs e)
    {
        SelectedAsset?.ResetCrop();
    }

    private static double LoadViewsColumnWidth()
    {
        try
        {
            if (File.Exists(ViewsColumnWidthFile)
                && double.TryParse(File.ReadAllText(ViewsColumnWidthFile),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var width)
                && double.IsFinite(width))
            {
                return Math.Clamp(width, 200, MaxViewsColumnWidth);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(exception.Message);
        }

        return 250;
    }

    private void ContentWorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged)
        {
            UpdateViewsColumnWidth(e.NewSize.Width);
        }
    }

    private void UpdateViewsColumnWidth(double workspaceWidth)
    {
        if (workspaceWidth <= 0 || ViewsColumn is null || ContentWorkspace.ColumnDefinitions.Count < 5)
        {
            return;
        }

        // Réserve la largeur minimale de l’aperçu et du panneau droit.
        var columns = ContentWorkspace.ColumnDefinitions;
        var reservedWidth = columns[1].Width.Value + columns[2].MinWidth
            + columns[3].Width.Value + columns[4].Width.Value;
        var maxWidth = Math.Clamp(workspaceWidth - reservedWidth,
            ViewsColumn.MinWidth, MaxViewsColumnWidth);
        ViewsColumn.MaxWidth = maxWidth;
        ViewsColumn.Width = new GridLength(Math.Clamp(preferredViewsColumnWidth,
            ViewsColumn.MinWidth, maxWidth));
    }

    private void ViewsSplitterDragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        if (!e.Canceled)
        {
            SaveViewsColumnWidth();
        }
    }

    private void ViewsSplitterKeyUp(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right)
        {
            SaveViewsColumnWidth();
        }
    }

    private void SaveViewsColumnWidth()
    {
        preferredViewsColumnWidth = ViewsColumn.Width.Value;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ViewsColumnWidthFile)!);
            File.WriteAllText(ViewsColumnWidthFile,
                preferredViewsColumnWidth.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(exception.Message);
        }
    }

    private void PreviewHostSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdatePreviewViewportSize();
        // Drawn again at the new size once the resize settles
        if (GetPreviewPixelWidth() != PreviewBitmap?.PixelWidth)
            QueuePreviewUpdate();
    }

    private void PreviewImageMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (SelectedAsset is null || !SelectedAsset.IsReady)
        {
            return;
        }

        isDraggingPreview = true;
        dragStartPoint = e.GetPosition(PreviewViewport);
        dragStartPanX = SelectedAsset.PanX;
        dragStartPanY = SelectedAsset.PanY;
        PreviewViewport.CaptureMouse();
        e.Handled = true;
    }

    private void PreviewImageMouseMove(object sender, MouseEventArgs e)
    {
        if (!isDraggingPreview || SelectedAsset is null)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            isDraggingPreview = false;
            PreviewViewport.ReleaseMouseCapture();
            return;
        }

        var point = e.GetPosition(PreviewViewport);
        var width = Math.Max(1.0, PreviewViewport.ActualWidth);
        var height = Math.Max(1.0, PreviewViewport.ActualHeight);
        SelectedAsset.PanX = dragStartPanX + (point.X - dragStartPoint.X) / (width / 2.0);
        SelectedAsset.PanY = dragStartPanY + (point.Y - dragStartPoint.Y) / (height / 2.0);
        e.Handled = true;
    }

    private void PreviewImageMouseUp(object sender, MouseButtonEventArgs e)
    {
        isDraggingPreview = false;
        PreviewViewport.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void PreviewImageMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (SelectedAsset is null || !SelectedAsset.IsReady)
        {
            return;
        }

        var factor = e.Delta > 0 ? 1.10 : 1.0 / 1.10;
        SelectedAsset.Zoom *= factor;
        e.Handled = true;
    }

    private void PreviewImageDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasSupportedDroppedImage(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void PreviewImageDrop(object sender, DragEventArgs e)
    {
        if (!HasSupportedDroppedImage(e.Data))
        {
            return;
        }

        var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
        SetSelectedSource(files[0]);
        e.Handled = true;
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
            PackNameTextBox.Text = string.Empty;
            AuthorTextBox.Text = string.Empty;
            VersionTextBox.Text = Loc.Get("DefaultVersion");
            DescriptionTextBox.Text = string.Empty;
            communityPreviewPath = null;
            RefreshCommunityPreviewUi();
            RefreshPackIdUi();
            foreach (var asset in Assets)
            {
                asset.SourcePath = null;
                asset.IsFinalAsset = false;
                asset.FlipHorizontal = false;
                asset.ResetCrop();
            }

            CurrentProjectPath = null;
            ShowVisualStep("Content");
            ClearPreviewSourceCache();
            PreviewBitmap = null;
            SelectedAsset = Assets.FirstOrDefault();
            IsDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".avpc");
            StatusText = Loc.Get("StatusNewProject");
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
            Title = Loc.Get("DialogOpenProject"),
            Filter = PackCreatorWindow.ProjectFilter("FilterOpenProject"),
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
            var document = VisualPackProjectService.Load(projectPath);
            suppressDirtyState = true;
            var upgradedLegacyProject = string.IsNullOrWhiteSpace(document.PackId);
            currentPackId = upgradedLegacyProject
                ? CreatePackId(document.PackName)
                : document.PackId.Trim();
            PackNameTextBox.Text = document.PackName;
            AuthorTextBox.Text = document.Author;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;
            RefreshCommunityPreviewUi();
            RefreshPackIdUi();

            foreach (var asset in Assets)
            {
                var saved = document.Assets.FirstOrDefault(item =>
                    string.Equals(item.FileName, asset.FileName, StringComparison.OrdinalIgnoreCase));

                asset.SourcePath = saved?.SourcePath;
                asset.IsFinalAsset = saved?.IsFinalAsset ?? false;
                asset.FlipHorizontal = saved?.FlipHorizontal ?? false;
                asset.Zoom = saved?.Zoom ?? 1.0;
                asset.PanX = saved?.PanX ?? 0.0;
                asset.PanY = saved?.PanY ?? 0.0;
            }

            CurrentProjectPath = recovery ? null : projectPath;
            ShowVisualStep("Content");
            if (!recovery)
            {
                (OwnerWindow as PackCreatorWindow)?.RememberProject(projectPath);
                (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(Path.GetExtension(projectPath));
            }
            ClearPreviewSourceCache();
            IsDirty = recovery || upgradedLegacyProject;
            StatusText = recovery ? Loc.Get("RecoveryStatus") : upgradedLegacyProject
                ? Loc.Format("StatusLegacyProjectUpgraded", Path.GetFileName(projectPath))
                : Loc.Format("StatusProjectOpened", Path.GetFileName(projectPath));
            QueuePreviewUpdate();
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorProjectOpen"), exception);
        }
        finally
        {
            suppressDirtyState = false;
        }
    }

    internal void WriteProject(string path)
    {
        VisualPackProjectService.Save(
            path,
            currentPackId,
            PackNameTextBox.Text,
            AuthorTextBox.Text,
            VersionTextBox.Text,
            DescriptionTextBox.Text,
            communityPreviewPath,
            Assets);
    }

    private void SaveProjectClick(object sender, RoutedEventArgs e)
    {
        SaveProject(false);
    }

    private void SaveProjectAsClick(object sender, RoutedEventArgs e)
    {
        SaveProject(true);
    }

    internal bool HandleProjectShortcut(System.Windows.Input.KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.N: NewProjectClick(this, new RoutedEventArgs()); return true;
                case Key.O: OpenProjectClick(this, new RoutedEventArgs()); return true;
                case Key.S: SaveProject(false); return true;
                case Key.V when currentVisualStep == "Content" && SelectedAsset is not null &&
                                Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase:
                    if (!e.IsRepeat) PasteImage();
                    return true;
            }
        }
        else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.S)
        {
            SaveProject(true);
            return true;
        }
        return false;
    }

    private void PasteImage()
    {
        if (SelectedAsset is null)
            return;

        try
        {
            var path = clipboardImages.Paste();
            if (path is null)
            {
                StatusText = Loc.Get("VisualClipboardEmpty");
                return;
            }

            if (!string.Equals(SelectedAsset.SourcePath, path, StringComparison.OrdinalIgnoreCase))
                SetSelectedSource(path, Loc.Get("VisualClipboardImage"));
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("VisualClipboardError"), exception);
        }
    }

    internal void OnHostClosed() => clipboardImages.CleanUp();

    internal IEnumerable<string?> ClipboardSourcePaths => Assets.Select(asset => asset.SourcePath).Append(communityPreviewPath);

    internal void PruneClipboardImages(IEnumerable<string?> sourcePaths) => clipboardImages.Prune(sourcePaths);

    internal string StoreCommunityCover(BitmapSource cover) => clipboardImages.Store(cover);

    private void OfferProjectSave(string exportFolder) =>
        ProjectSaveOffer.AfterExport(OwnerWindow, CurrentProjectPath, isDirty, exportFolder, PackNameTextBox.Text, ".avpc",
            target => SaveProject(forceChoosePath: false, targetPath: target));

    private bool SaveProject(bool forceChoosePath, string? targetPath = null)
    {
        var path = targetPath ?? (forceChoosePath ? null : CurrentProjectPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            var dialog = new SaveFileDialog
            {
                Title = Loc.Get("DialogSaveProject"),
                Filter = Loc.Get("FilterSaveProject"),
                DefaultExt = ".avpc",
                AddExtension = true,
                FileName = string.IsNullOrWhiteSpace(CurrentProjectPath)
                    ? MakeSafeFileName(PackNameTextBox.Text) + ".avpc"
                    : Path.GetFileName(CurrentProjectPath)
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
            CurrentProjectPath = path;
            (OwnerWindow as PackCreatorWindow)?.RememberProject(path);
            IsDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".avpc");
            StatusText = Loc.Format("StatusProjectSaved", Path.GetFileName(path));
            return true;
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorProjectSave"), exception);
            return false;
        }
    }

    private bool ValidateExport()
    {
        NormalizeMetadataFields();
        EnsurePackId();
        return ValidateCommunity(PackValidationOperation.Export) && ValidateProject(false);
    }

    private async void ImportIntoPlayniteClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateExport()) return;
        await PlaynitePackImport.ImportAsync(OwnerWindow, PackArchiveKind.Visual, GenerateZip, status => StatusText = status);
    }

    private void GenerateZip(string destinationPath)
    {
        var packId = currentPackId!;
        var name = PackNameTextBox.Text;
        var author = AuthorTextBox.Text;
        var version = VersionTextBox.Text;
        var description = DescriptionTextBox.Text;
        var preview = communityPreviewPath;
        var payload = Assets.ToArray();
        var total = Assets.Count(asset => asset.IsReady);
        ProcessingWindow.Run(OwnerWindow, Loc.Get("StatusGeneratingPack"), report =>
            VisualPackExportService.Export(
                destinationPath, packId, name, author, version, description, preview,
                payload,
                (step, assetName) => ProcessingWindow.ReportItem(report, assetName, step, total)), allowCancel: true);
    }

    private async void TestInThemeClick(object sender, RoutedEventArgs e)
    {
        var images = Assets.Where(asset => asset.IsReady).ToArray();
        if (images.Length == 0) return;
        await PlayniteLoginPreview.TestPackAsync(OwnerWindow, PackArchiveKind.Visual,
            directory => ProcessingWindow.Run(OwnerWindow, Loc.Get("PackThemeTestStarting"), report =>
            {
                for (var index = 0; index < images.Length; index++)
                {
                    var asset = images[index];
                    ProcessingWindow.ReportItem(report, asset.DisplayName, index + 1, images.Length);
                    using var output = File.Create(Path.Combine(directory, asset.FileName));
                    VisualPackExportService.WriteImage(asset, output);
                }
            }, allowCancel: true),
            status => StatusText = status);
    }

    private void ExportZipClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateExport()) return;

        var dialog = new SaveFileDialog
        {
            Title = Loc.Get("DialogExportPack"),
            Filter = Loc.Get("FilterVisualPackZip"),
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

            StatusText = Loc.Format("StatusPackExported", Path.GetFileName(dialog.FileName));
            OfferProjectSave(Path.GetDirectoryName(dialog.FileName)!);
            ProcessingWindow.ShowExportCompleted(OwnerWindow, dialog.FileName);
        }
        catch (OperationCanceledException)
        {
            StatusText = Loc.Get("ProcessingCancelled");
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorPackExport"), exception);
        }
    }


    private void MetadataTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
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

    private void ShareCommunityPackClick(object sender, RoutedEventArgs e)
    {
        const string submissionUrl = "https://github.com/Mike-Aniki/AnikiCommunityPacks/issues/new?template=visual-pack-submission.yml";

        NormalizeMetadataFields();
        EnsurePackId();
        if (!ValidateProject(false) || !ValidateCommunity(PackValidationOperation.Publish))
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
            var payload = Assets.ToArray();
            var total = Assets.Count(asset => asset.IsReady);
            CommunitySubmissionService.PrepareAndOpen(
                OwnerWindow,
                new CommunitySubmissionContext
                {
                    PackId = currentPackId,
                    Kind = PackArchiveKind.Visual,
                    PackName = PackNameTextBox.Text,
                    Author = AuthorTextBox.Text,
                    Version = VersionTextBox.Text
                },
                submissionUrl,
                destination => ProcessingWindow.Run(OwnerWindow, Loc.Get("StatusGeneratingPack"), report =>
                    VisualPackExportService.Export(
                        destination, packId, name, author, version, description, preview,
                        payload,
                        (step, assetName) => ProcessingWindow.ReportItem(report, assetName, step, total)), allowCancel: true),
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

    private void AssetPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VisualPackAssetState.ReviewThumbnail) or nameof(VisualPackAssetState.ReviewWillUpscale)) return;
        if (e.PropertyName == nameof(VisualPackAssetState.SourcePath))
            (OwnerWindow as PackCreatorWindow)?.QueueClipboardCleanup();
        MarkDirty();

        if (e.PropertyName == nameof(VisualPackAssetState.IsReady))
        {
            if (ReferenceEquals(sender, SelectedAsset)) OnPropertyChanged(nameof(CanUsePreviewAsCover));
            OnPropertyChanged(nameof(MissingRequiredAssets));
            OnPropertyChanged(nameof(MissingAssetChecklist));
            OnPropertyChanged(nameof(ViewsProgress));
            OnPropertyChanged(nameof(HasTestImages));
            OnPropertyChanged(nameof(ViewsProgressFraction));
            OnPropertyChanged(nameof(RequiredViewsReady));
            UpdateStepStyles();
            OnPropertyChanged(nameof(AllViewsReady));
            OnPropertyChanged(nameof(ExportDetailsReady));
        }

        if (ReferenceEquals(sender, SelectedAsset))
        {
            QueuePreviewUpdate();
        }
    }

    private void SetSelectedSource(string path, string? sourceName = null)
    {
        if (SelectedAsset is null)
        {
            return;
        }

        try
        {
            var bitmap = ImageRenderService.LoadBitmap(path);
            cachedSourcePath = path;
            cachedSourceBitmap = bitmap;
            if (string.Equals(SelectedAsset.SourcePath, path, StringComparison.Ordinal))
            {
                SelectedAsset.RefreshListThumbnail();
            }
            else
            {
                SelectedAsset.SourcePath = path;
            }
            SelectedAsset.IsFinalAsset = false;
            SelectedAsset.ResetCrop();
            StatusText = Loc.Format("StatusLoadedForAsset", sourceName ?? Path.GetFileName(path), SelectedAsset.DisplayName);
            UpdatePreview();
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorUnsupportedImage"), exception);
        }
    }

    private void QueuePreviewUpdate()
    {
        if (!IsLoaded)
        {
            return;
        }

        previewTimer.Stop();
        previewTimer.Start();
    }

    private void UpdatePreview()
    {
        previewTimer.Stop();

        if (SelectedAsset is null)
        {
            PreviewBitmap = null;
            OnPropertyChanged(nameof(SourceThumbnail));
            OnPropertyChanged(nameof(SourceDimensionsText));
            OnPropertyChanged(nameof(SourceWillUpscale));
            return;
        }
        if (!SelectedAsset.IsReady)
        {
            try
            {
                var emptyWidth = GetPreviewPixelWidth();
                var emptyHeight = Math.Max(1, (int)Math.Round(emptyWidth * SelectedAsset.Definition.Height / (double)SelectedAsset.Definition.Width));
                PreviewBitmap = ShowUiPreview
                    ? ImageRenderService.RenderInterfacePreview(SelectedAsset.FileName, emptyWidth, emptyHeight, GetHomeProfileCard(SelectedAsset))
                    : null;
            }
            catch (Exception exception)
            {
                PreviewBitmap = null;
                StatusText = Loc.Format("StatusPreviewError", exception.Message);
            }
            OnPropertyChanged(nameof(SourceThumbnail));
            OnPropertyChanged(nameof(SourceDimensionsText));
            OnPropertyChanged(nameof(SourceWillUpscale));
            return;
        }

        try
        {
            var path = SelectedAsset.SourcePath!;
            var source = cachedSourceBitmap;
            if (source is null || !string.Equals(cachedSourcePath, path, StringComparison.OrdinalIgnoreCase))
            {
                source = ImageRenderService.LoadBitmap(path);
                cachedSourcePath = path;
                cachedSourceBitmap = source;
            }

            var previewWidth = GetPreviewPixelWidth();
            var previewHeight = Math.Max(
                1,
                (int)Math.Round(previewWidth * SelectedAsset.Definition.Height / (double)SelectedAsset.Definition.Width));
            PreviewBitmap = ImageRenderService.RenderThemePreview(
                source,
                previewWidth,
                previewHeight,
                SelectedAsset,
                ShowUiPreview,
                GetHomeProfileCard(SelectedAsset));
        }
        catch (Exception exception)
        {
            PreviewBitmap = null;
            StatusText = Loc.Format("StatusPreviewError", exception.Message);
        }
        OnPropertyChanged(nameof(SourceThumbnail));
        OnPropertyChanged(nameof(SourceDimensionsText));
        OnPropertyChanged(nameof(SourceWillUpscale));
    }

    // Home preview: the pack's profile card image, else its Profile image like the theme does
    private BitmapSource? GetHomeProfileCard(VisualPackAssetState preview)
    {
        if (!string.Equals(preview.FileName, "Welcome.jpg", StringComparison.OrdinalIgnoreCase))
            return null;
        var asset = Assets.FirstOrDefault(item => item.IsReady && item.FileName == "HomeProfileCard.jpg")
            ?? Assets.FirstOrDefault(item => item.IsReady && item.FileName == "StatView.jpg");
        if (asset is null)
            return null;
        try
        {
            // Kept while Home is adjusted: the card image does not change meanwhile
            var key = FormattableString.Invariant(
                $"{asset.FileName}|{asset.SourcePath}|{File.GetLastWriteTimeUtc(asset.SourcePath!).Ticks}|{asset.Zoom}|{asset.PanX}|{asset.PanY}|{asset.FlipHorizontal}|{asset.IsFinalAsset}");
            if (cachedHomeProfileCardKey != key)
            {
                cachedHomeProfileCard = ImageRenderService.Render(ImageRenderService.LoadBitmap(asset.SourcePath!), 1136, 308, asset);
                cachedHomeProfileCardKey = key;
            }
            return cachedHomeProfileCard;
        }
        catch (Exception)
        {
            // An unreadable card image must not hide the Home preview
            return null;
        }
    }

    // The preview is drawn at the pixels it covers on screen: enlarging a smaller picture blurs its text
    private int GetPreviewPixelWidth()
    {
        var width = PreviewViewport.Width;
        if (double.IsNaN(width) || width <= 0)
            return 720;
        return (int)Math.Clamp(Math.Round(width * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX), 320, 1920);
    }

    private void UpdatePreviewViewportSize()
    {
        if (!IsLoaded || SelectedAsset is null || PreviewHost.ActualWidth <= 0 || PreviewHost.ActualHeight <= 0)
        {
            return;
        }

        var availableWidth = Math.Max(100.0, PreviewHost.ActualWidth - 30.0);
        var availableHeight = Math.Max(100.0, PreviewHost.ActualHeight - 30.0);
        var targetRatio = SelectedAsset.Definition.Width / (double)SelectedAsset.Definition.Height;
        var availableRatio = availableWidth / availableHeight;

        if (availableRatio > targetRatio)
        {
            PreviewViewport.Height = availableHeight;
            PreviewViewport.Width = availableHeight * targetRatio;
        }
        else
        {
            PreviewViewport.Width = availableWidth;
            PreviewViewport.Height = availableWidth / targetRatio;
        }
    }

    private void UpdatePreviewOverlay()
    {
        PreviewOverlayBitmap = null;

        var resourcePath = SelectedAsset?.Definition.PreviewOverlayResource;
        if (string.IsNullOrWhiteSpace(resourcePath))
        {
            return;
        }

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(
                "pack://application:,,,/" + resourcePath.TrimStart('/'),
                UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            PreviewOverlayBitmap = bitmap;
        }
        catch (Exception exception)
        {
            StatusText = Loc.Format("StatusUiPreviewError", exception.Message);
        }
    }

    private bool ValidateProject(bool showSuccessMessage)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(PackNameTextBox.Text))
        {
            errors.Add(Loc.Get("ValidationEnterPackName"));
        }

        if (string.IsNullOrWhiteSpace(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("ValidationEnterVersion"));
        }
        else if (!IsValidPackVersion(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("ValidationInvalidVersion"));
        }

        var missing = Assets.Where(asset => !asset.IsReady && !asset.Definition.Optional).ToList();
        if (missing.Count > 0)
        {
            errors.Add(Loc.Format("ValidationMissingImages", string.Join(", ", missing.Select(asset => asset.FileName))));
        }

        if (errors.Count == 0)
        {
            StatusText = Loc.Format("StatusProjectValid", Assets.Count);
            if (showSuccessMessage)
            {
                CreatorDialog.Show(
                    OwnerWindow,
                    Loc.Get("ValidationReadyMessage"),
                    Loc.Get("ValidationCompleteTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            return true;
        }

        StatusText = Loc.Get("StatusValidationFailed");
        CreatorDialog.Show(
            OwnerWindow,
            string.Join("\n\n", errors),
            Loc.Get("ValidationIncompleteTitle"),
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

        return false;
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
            .Normalize(System.Text.NormalizationForm.FormD);
        var builder = new System.Text.StringBuilder();

        foreach (var character in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) ==
                System.Globalization.UnicodeCategory.NonSpacingMark)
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
            slug = "custom-visual-pack";
        }

        var suffix = Guid.NewGuid().ToString("N")[..8];
        return $"{slug}-{suffix}";
    }

    private static bool IsValidPackVersion(string version)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(
            version.Trim(),
            @"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$");
    }

    private bool ConfirmDiscardChanges()
    {
        if (!IsDirty)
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
            IsDirty = true;
            (OwnerWindow as PackCreatorWindow)?.ScheduleRecoveryDraft(".avpc", WriteProject);
        }
    }

    private void ClearPreviewSourceCache()
    {
        cachedSourcePath = null;
        cachedSourceBitmap = null;
        OnPropertyChanged(nameof(SourceThumbnail));
        OnPropertyChanged(nameof(SourceDimensionsText));
        OnPropertyChanged(nameof(SourceWillUpscale));
    }

    private static bool HasSupportedDroppedImage(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop))
        {
            return false;
        }

        var files = data.GetData(DataFormats.FileDrop) as string[];
        if (files is null || files.Length == 0 || !File.Exists(files[0]))
        {
            return false;
        }

        var extension = Path.GetExtension(files[0]);
        return new[] { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff" }
            .Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    private static string MakeSafeFileName(string value)
    {
        var result = string.IsNullOrWhiteSpace(value) ? "VisualPack" : value.Trim();
        foreach (var character in Path.GetInvalidFileNameChars())
        {
            result = result.Replace(character, '_');
        }

        return string.IsNullOrWhiteSpace(result) ? "VisualPack" : result;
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

    public bool HasUnsavedChanges => IsDirty;

    public bool ConfirmClose()
    {
        return ConfirmDiscardChanges();
    }

    private Window OwnerWindow => Window.GetWindow(this)
        ?? Application.Current.MainWindow
        ?? throw new InvalidOperationException(Loc.Get("CreatorHostMissing"));

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void UsePreviewAsCoverClick(object sender, RoutedEventArgs e)
    {
        if (!CanUsePreviewAsCover || SelectedAsset is not { SourcePath: string sourcePath } asset)
            return;

        try
        {
            var source = ImageRenderService.LoadBitmap(sourcePath);
            var cover = ImageRenderService.RenderThemePreview(
                source, asset.Definition.Width, asset.Definition.Height, asset, applyThemeEffect: true, GetHomeProfileCard(asset));
            if (SetCommunityPreview(StoreCommunityCover(cover)))
                CreatorDialog.ShowCommunityPreviewCreated(OwnerWindow);
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorCommunityPreview"), exception);
        }
        finally
        {
            (OwnerWindow as PackCreatorWindow)?.QueueClipboardCleanup();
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

    private static string? DroppedCommunityPreview(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop) || data.GetData(DataFormats.FileDrop) is not string[] files || files.Length != 1)
            return null;
        return File.Exists(files[0]) && new[] { ".jpg", ".jpeg", ".png" }.Contains(Path.GetExtension(files[0]), StringComparer.OrdinalIgnoreCase)
            ? files[0] : null;
    }

    private void CommunityPreviewDragOver(object sender, DragEventArgs e)
    {
        var valid = DroppedCommunityPreview(e.Data) is not null;
        e.Effects = valid ? DragDropEffects.Copy : DragDropEffects.None;
        if (sender is Border border)
            border.BorderBrush = valid ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(212, 182, 124))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 74, 74));
        e.Handled = true;
    }

    private void CommunityPreviewDragLeave(object sender, DragEventArgs e)
    {
        if (sender is Border border)
            border.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 74, 74));
    }

    private void CommunityPreviewDrop(object sender, DragEventArgs e)
    {
        CommunityPreviewDragLeave(sender, e);
        if (DroppedCommunityPreview(e.Data) is string path) SetCommunityPreview(path);
        e.Handled = true;
    }

    private bool SetCommunityPreview(string path)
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
            (OwnerWindow as PackCreatorWindow)?.QueueClipboardCleanup();
            return true;
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorCommunityPreview"), exception);
            return false;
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
        previewFileText.ToolTip = communityPreviewPath ?? string.Empty;
        clearPreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(communityPreviewPath);
        RefreshPackIdUi();
    }

    private void RefreshPackIdUi()
    {
        OnPropertyChanged(nameof(ExportMissingDetails));
        OnPropertyChanged(nameof(ExportChecklist));
        OnPropertyChanged(nameof(ExportDetailsReady));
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

    private void RestoreFromZipClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges())
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogRestoreVisualZip"),
            Filter = Loc.Get("FilterVisualPackZip"),
            CheckFileExists = true
        };

        if (dialog.ShowDialog(OwnerWindow) != true)
        {
            return;
        }

        try
        {
            var restorePath = dialog.FileName;
            var restored = PackRestorePrompt.Run(OwnerWindow, restorePath, PackArchiveKind.Visual);
            if (restored is null) return;
            var document = VisualPackProjectService.Load(restored.ProjectPath);

            suppressDirtyState = true;
            currentPackId = document.PackId.Trim();
            PackNameTextBox.Text = document.PackName;
            AuthorTextBox.Text = document.Author;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;
            RefreshCommunityPreviewUi();

            foreach (var asset in Assets)
            {
                var saved = document.Assets.FirstOrDefault(item =>
                    string.Equals(item.FileName, asset.FileName, StringComparison.OrdinalIgnoreCase));
                asset.SourcePath = saved?.SourcePath;
                asset.IsFinalAsset = saved?.IsFinalAsset ?? false;
                asset.Zoom = saved?.Zoom ?? 1.0;
                asset.PanX = saved?.PanX ?? 0.0;
                asset.PanY = saved?.PanY ?? 0.0;
                asset.FlipHorizontal = saved?.FlipHorizontal ?? false;
            }

            CurrentProjectPath = restored.ProjectPath;
            ShowVisualStep("Content");
            ClearPreviewSourceCache();
            IsDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".avpc");
            SelectedAsset = Assets.FirstOrDefault();
            StatusText = Loc.Format(restored.Reused ? "StatusProjectOpened" : "StatusProjectRestored", Path.GetFileName(restored.ProjectPath));
            QueuePreviewUpdate();

            if (!restored.Reused) CreatorDialog.Show(
                OwnerWindow,
                Loc.Format("RestoreVisualSuccessMessage", restored.RestoreDirectory),
                Loc.Get("RestoreSuccessTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorProjectRestore"), exception);
        }
        finally
        {
            suppressDirtyState = false;
        }
    }

    internal void LoadRestoredProjectFromComplete(string projectPath)
    {
        var document = VisualPackProjectService.Load(projectPath);

        suppressDirtyState = true;
        try
        {
            currentPackId = document.PackId.Trim();
            PackNameTextBox.Text = document.PackName;
            AuthorTextBox.Text = document.Author;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;
            RefreshCommunityPreviewUi();

            foreach (var asset in Assets)
            {
                var saved = document.Assets.FirstOrDefault(item =>
                    string.Equals(item.FileName, asset.FileName, StringComparison.OrdinalIgnoreCase));

                asset.SourcePath = saved?.SourcePath;
                asset.IsFinalAsset = saved?.IsFinalAsset ?? false;
                asset.Zoom = saved?.Zoom ?? 1.0;
                asset.PanX = saved?.PanX ?? 0.0;
                asset.PanY = saved?.PanY ?? 0.0;
                asset.FlipHorizontal = saved?.FlipHorizontal ?? false;
            }

            CurrentProjectPath = projectPath;
            ShowVisualStep("Content");
            ClearPreviewSourceCache();
            IsDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".avpc");
            SelectedAsset = Assets.FirstOrDefault();
            StatusText = Loc.Format("StatusProjectRestored", Path.GetFileName(projectPath));
            QueuePreviewUpdate();
        }
        finally
        {
            suppressDirtyState = false;
        }
    }

    private bool ValidateCommunity(PackValidationOperation operation)
    {
        var result = PackValidationService.ValidateCommon(PackArchiveKind.Visual,
            currentPackId, PackNameTextBox.Text, AuthorTextBox.Text,
            VersionTextBox.Text, DescriptionTextBox.Text, communityPreviewPath, operation);
        if (result.IsValid) return true;
        CreatorDialog.Show(OwnerWindow, PackValidationService.FormatErrors(result),
            Loc.Get(operation == PackValidationOperation.Publish
                ? "ValidationPublishBlockedTitle" : "ValidationExportBlockedTitle"),
            MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    internal bool HasCompleteDraft => Assets.Any(a => !string.IsNullOrWhiteSpace(a.SourcePath));
    internal string? CompleteDraftId => currentPackId;

    internal CompletePackDraft? CaptureCompleteDraft(bool allowEmpty = false)
    {
        if (!allowEmpty && !HasCompleteDraft) return null;
        EnsurePackId();
        RefreshPackIdUi();
        return new CompletePackDraft
        {
            Kind = PackArchiveKind.Visual, Id = currentPackId!, Name = PackNameTextBox.Text.Trim(),
            Author = AuthorTextBox.Text.Trim(), Version = VersionTextBox.Text.Trim(),
            Description = DescriptionTextBox.Text.Trim(), PreviewPath = communityPreviewPath,
            Assets = Assets.Select(a => new VisualPackAssetProjectState { FileName = a.FileName, SourcePath = a.SourcePath, IsFinalAsset = a.IsFinalAsset, FlipHorizontal = a.FlipHorizontal, Zoom = a.Zoom, PanX = a.PanX, PanY = a.PanY }).ToList()
        };
    }

    internal void ShowCompleteDraftStep(bool metadata) => ShowVisualStep(metadata ? "Export" : "Content");

    internal void LoadCompleteDraft(string path)
    {
        LoadRestoredProjectFromComplete(path);
        CurrentProjectPath = null;
        MarkDirty();
    }
}
