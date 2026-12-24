using AnikiVisualPackCreator.Models;
using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Diagnostics;
using System.ComponentModel;
using System.Windows.Threading;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AnikiVisualPackCreator;

public partial class LoginPackWindow : UserControl, INotifyPropertyChanged
{
    private string? currentProjectPath;
    private string? communityPreviewPath;
    private string? currentPackId;
    private string? videoSourcePath;
    private LoginPackMediaInfo? currentMediaInfo;
    private bool isDirty;
    private bool suppressDirtyState = true;
    private bool exportStep;
    private bool previewReady;
    private bool previewPlaying;
    private bool generatingCover;
    private bool loopPreview = true;
    private bool updatingPosition;
    private readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    public event PropertyChangedEventHandler? PropertyChanged;


    public LoginPackWindow()
    {
        InitializeComponent();
        AdaptivePackLayout.Attach(this, WorkspaceScroll, ProjectSteps, ProjectNameLabel, ExportPreviewPanel, compact =>
        {
            PreviewHost.Height = compact ? 280 : double.NaN;
            AdaptivePackLayout.PlaceBelow(PreviewActions, compact, 1, 2);
        },
        (ContentWorkspace, [VideoEditorPanel, VideoSidebar]),
        (ExportWorkspace, [ExportMainPanel, ExportSidebar]));
        DataContext = this;
        VersionTextBox.Text = Loc.Get("DefaultVersion");
        suppressDirtyState = false;
        previewTimer.Tick += (_, _) => UpdatePreviewPosition();
        statusTimer.Tick += (_, _) => { statusTimer.Stop(); StatusTextBlock.Text = string.Empty; };
        Loaded += (_, _) => { RefreshCommunityPreviewUi(); RefreshUi(); UpdateStepStyles(); if (HasVideo && !exportStep && PreviewPlayer.Source is null) StartPreview(); };
    }

    private void NewProjectClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges())
        {
            return;
        }

        ShowStep(false);
        suppressDirtyState = true;
        currentProjectPath = null;
        currentPackId = null;
        PackNameTextBox.Text = string.Empty;
        AuthorTextBox.Text = string.Empty;
        VersionTextBox.Text = Loc.Get("DefaultVersion");
        DescriptionTextBox.Text = string.Empty;
        communityPreviewPath = null;
        RefreshCommunityPreviewUi();
        RefreshPackIdUi();
        videoSourcePath = null;
        currentMediaInfo = null;
        StopPreview();
        suppressDirtyState = false;
        isDirty = false;
        (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".alpc");
        SetStatus(Loc.Get("LoginStatusNewProject"));
        RefreshUi();
    }

    private void OpenProjectClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogOpenLoginProject"),
            Filter = PackCreatorWindow.ProjectFilter("FilterOpenLoginProject")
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
            suppressDirtyState = true;
            var document = LoginPackProjectService.Load(projectPath);
            ShowStep(false);
            currentProjectPath = recovery ? null : projectPath;
            if (!recovery)
            {
                (OwnerWindow as PackCreatorWindow)?.RememberProject(projectPath);
                (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(Path.GetExtension(projectPath));
            }
            currentPackId = string.IsNullOrWhiteSpace(document.PackId) ? null : document.PackId;
            PackNameTextBox.Text = document.PackName ?? string.Empty;
            AuthorTextBox.Text = document.Author ?? string.Empty;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;
            RefreshCommunityPreviewUi();
            RefreshPackIdUi();

            videoSourcePath = null;
            currentMediaInfo = null;
            StopPreview();

            if (!string.IsNullOrWhiteSpace(document.VideoSourcePath) && File.Exists(document.VideoSourcePath))
            {
                LoadVideo(document.VideoSourcePath, updateStatus: false, markDirty: false);
            }
            else if (!string.IsNullOrWhiteSpace(document.VideoSourcePath))
            {
                SetStatus(Loc.Format("LoginStatusVideoMissingOnOpen", Path.GetFileName(document.VideoSourcePath)));
            }

            suppressDirtyState = false;
            isDirty = recovery;
            if (recovery && (string.IsNullOrWhiteSpace(document.VideoSourcePath) || File.Exists(document.VideoSourcePath)))
                SetStatus(Loc.Get("RecoveryStatus"));
            else if (string.IsNullOrWhiteSpace(StatusTextBlock.Text) ||
                string.Equals(StatusTextBlock.Text, Loc.Get("LoginStatusSelect"), StringComparison.Ordinal))
            {
                SetStatus(Loc.Format("StatusProjectOpened", Path.GetFileName(projectPath)));
            }

            RefreshUi();
        }
        catch (Exception exception)
        {
            suppressDirtyState = false;
            ShowError(Loc.Get("ErrorLoginProjectOpen"), exception);
        }
    }

    internal void WriteProject(string path)
    {
        LoginPackProjectService.Save(
            path,
            currentPackId ?? string.Empty,
            PackNameTextBox.Text,
            AuthorTextBox.Text,
            VersionTextBox.Text,
            DescriptionTextBox.Text,
            communityPreviewPath,
            videoSourcePath);
    }

    private void SaveProjectClick(object sender, RoutedEventArgs e)
    {
        SaveProject(forceChoosePath: false);
    }

    private void OfferProjectSave(string exportFolder) =>
        ProjectSaveOffer.AfterExport(OwnerWindow, currentProjectPath, isDirty, exportFolder, PackNameTextBox.Text, ".alpc",
            target => SaveProject(forceChoosePath: false, targetPath: target));

    private bool SaveProject(bool forceChoosePath, string? targetPath = null)
    {
        var path = targetPath ?? (forceChoosePath ? null : currentProjectPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            var dialog = new SaveFileDialog
            {
                Title = Loc.Get("DialogSaveLoginProject"),
                Filter = Loc.Get("FilterSaveLoginProject"),
                DefaultExt = ".alpc",
                AddExtension = true,
                FileName = MakeSafeFileName(PackNameTextBox.Text) + ".alpc"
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
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".alpc");
            NotifyUi();
            SetStatus(Loc.Format("StatusProjectSaved", Path.GetFileName(path)));
            return true;
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorLoginProjectSave"), exception);
            return false;
        }
    }

    private void SelectVideoClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogSelectLoginVideo"),
            Filter = Loc.Get("FilterMp4Files")
        };

        if (dialog.ShowDialog(OwnerWindow) != true)
        {
            return;
        }

        ImportVideo(dialog.FileName);
    }

    private void ClearVideoClick(object sender, RoutedEventArgs e)
    {
        videoSourcePath = null;
        currentMediaInfo = null;
        StopPreview();
        MarkDirty();
        RefreshUi();
        SetStatus(Loc.Get("LoginStatusCleared"));
    }

    private void RestartPreviewClick(object sender, RoutedEventArgs e)
    {
        if (!HasAssignedVideo())
        {
            return;
        }

        StartPreview();
        SetStatus(Loc.Get("LoginStatusPreviewing"));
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
        await PlaynitePackImport.ImportAsync(OwnerWindow, PackArchiveKind.Login, GenerateZip, SetStatus);
    }

    private bool startingThemeTest;

    private async void TestInThemeClick(object sender, RoutedEventArgs e)
    {
        if (startingThemeTest || videoSourcePath is not { } video) return;
        startingThemeTest = true;
        try
        {
            LoginPackExportService.ValidateVideoFile(video);
            if (!PlaynitePackImportRequest.TryGetLaunchTarget(OwnerWindow, out var executable)) return;
            SetStatus(Loc.Get("LoginThemeTestStarting"));
            await PlayniteLoginPreview.StartAsync(executable!, video);
            SetStatus(Loc.Get("LoginThemeTestPlaying"));
        }
        catch (Exception exception)
        {
            if (IsLoaded) ShowError(Loc.Get("LoginThemeTestAction"), exception);
        }
        finally
        {
            startingThemeTest = false;
        }
    }

    private void GenerateZip(string destinationPath)
    {
        var packId = currentPackId!;
        var name = PackNameTextBox.Text;
        var author = AuthorTextBox.Text;
        var version = VersionTextBox.Text;
        var description = DescriptionTextBox.Text;
        var preview = communityPreviewPath;
        var payload = videoSourcePath!;
        var total = 1;
        ProcessingWindow.Run(OwnerWindow, Loc.Get("LoginStatusGeneratingPack"), report =>
            LoginPackExportService.Export(
                destinationPath, packId, name, author, version, description, preview,
                payload,
                (step, assetName) => ProcessingWindow.ReportItem(report, assetName, step, total)), allowCancel: true);
    }

    private void ExportZipClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateExport()) return;

        var dialog = new SaveFileDialog
        {
            Title = Loc.Get("DialogExportLoginPack"),
            Filter = Loc.Get("FilterLoginPackZip"),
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

            SetStatus(Loc.Format("LoginStatusPackExported", Path.GetFileName(dialog.FileName)));
            OfferProjectSave(Path.GetDirectoryName(dialog.FileName)!);
            ProcessingWindow.ShowExportCompleted(OwnerWindow, dialog.FileName);
        }
        catch (OperationCanceledException)
        {
            SetStatus(Loc.Get("ProcessingCancelled"));
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorLoginPackExport"), exception);
        }
    }


    private void ShareCommunityPackClick(object sender, RoutedEventArgs e)
    {
        const string submissionUrl = "https://github.com/Mike-Aniki/AnikiCommunityPacks/issues/new?template=login-pack-submission.yml";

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
            var payload = videoSourcePath!;
            var total = 1;
            CommunitySubmissionService.PrepareAndOpen(
                OwnerWindow,
                new CommunitySubmissionContext
                {
                    PackId = currentPackId!,
                    Kind = PackArchiveKind.Login,
                    PackName = PackNameTextBox.Text,
                    Author = AuthorTextBox.Text,
                    Version = VersionTextBox.Text
                },
                submissionUrl,
                destination => ProcessingWindow.Run(OwnerWindow, Loc.Get("LoginStatusGeneratingPack"), report =>
                    LoginPackExportService.Export(
                        destination, packId, name, author, version, description, preview,
                        payload,
                        (step, assetName) => ProcessingWindow.ReportItem(report, assetName, step, total)), allowCancel: true),
                SetStatus,
                OfferProjectSave);
        }
        catch (OperationCanceledException)
        {
            SetStatus(Loc.Get("ProcessingCancelled"));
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
            errors.Add(Loc.Get("LoginValidationEnterPackName"));
        }

        if (string.IsNullOrWhiteSpace(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("LoginValidationEnterVersion"));
        }
        else if (!IsValidPackVersion(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("ValidationInvalidVersion"));
        }

        if (!HasAssignedVideo())
        {
            errors.Add(Loc.Get("LoginValidationSelectVideo"));
        }
        else
        {
            try
            {
                currentMediaInfo = LoginPackExportService.ValidateVideoFile(videoSourcePath!);
            }
            catch (Exception exception)
            {
                errors.Add(exception.Message);
            }
        }

        RefreshUi();

        if (errors.Count == 0)
        {
            SetStatus(Loc.Get("LoginStatusProjectValid"));
            return true;
        }

        SetStatus(Loc.Get("StatusValidationFailed"));
        CreatorDialog.Show(
            OwnerWindow,
            string.Join("\n\n", errors),
            Loc.Get("LoginValidationIncompleteTitle"),
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        return false;
    }

    private void VideoDropBorderDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasSupportedDroppedVideo(e.Data)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void VideoDropBorderDrop(object sender, DragEventArgs e)
    {
        if (!HasSupportedDroppedVideo(e.Data))
        {
            return;
        }

        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        e.Handled = true;
        ImportVideo(files![0]);
    }

    private void ImportVideo(string path)
    {
        var oversized = false;
        try
        {
            oversized = new FileInfo(path).Length >= Mp4InspectorService.MaxFileSizeBytes;
            if (oversized)
                AdaptVideo(path);
            else
                LoadVideo(path, updateStatus: true, markDirty: true);
        }
        catch (OperationCanceledException)
        {
            SetStatus(Loc.Get("ProcessingCancelled"));
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get(oversized ? "ErrorLoginAdaptation" : "ErrorUnsupportedLoginVideo"), exception);
        }
    }

    private void AdaptVideo(string source)
    {
        var info = Mp4InspectorService.InspectForAdaptation(source);
        if (info.Duration is not { } duration || duration <= TimeSpan.Zero)
            throw new InvalidDataException(Loc.Get("LoginAdaptUnknownDuration"));

        var sliderStyle = (Style)FindResource("VideoSlider");
        (TimeSpan Start, TimeSpan Duration)? retryRange = null;
        string? destination = null;
        while (LoginVideoAdaptationDialog.ChooseOptions(OwnerWindow, source, info, duration, sliderStyle, retryRange) is { } selection)
        {
            destination ??= ChooseAdaptedVideoPath(source);
            if (destination is null) return;

            var pending = Path.Combine(Path.GetDirectoryName(destination)!, $".login-copy-{Guid.NewGuid():N}.mp4");
            try
            {
                var acceptedSize = ProcessingWindow.Run(OwnerWindow, Loc.Get("LoginAdaptTitle"),
                    report => LoginVideoAdaptationService.TryEncode(source, pending, selection.Start, selection.Duration, report,
                        info.FramesPerSecond),
                    allowCancel: true);
                if (!acceptedSize)
                {
                    if (CreatorDialog.Show(OwnerWindow, Loc.Get("LoginAdaptStillTooLarge"), Loc.Get("LoginAdaptTitle"),
                            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                        return;

                    retryRange = selection;
                    continue;
                }

                if (!LoginVideoAdaptationDialog.Review(OwnerWindow, pending, info.FileSizeBytes)) return;

                File.Move(pending, destination, overwrite: true);
                LoadVideo(destination, updateStatus: true, markDirty: true);
                return;
            }
            finally
            {
                LoginVideoAdaptationService.DeleteTemporaryFile(pending);
            }
        }
    }

    private string? ChooseAdaptedVideoPath(string source)
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.Get("LoginAdaptSave"),
            Filter = Loc.Get("FilterMp4Files"),
            DefaultExt = ".mp4",
            AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(source) + "-login.mp4"
        };
        if (dialog.ShowDialog(OwnerWindow) != true) return null;

        var destination = Path.GetFullPath(dialog.FileName);
        if (string.Equals(destination, Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
        {
            ShowError(Loc.Get("ErrorLoginAdaptation"), new IOException(Loc.Get("LoginAdaptOriginalDestination")));
            return null;
        }
        if (!string.Equals(Path.GetExtension(destination), ".mp4", StringComparison.OrdinalIgnoreCase))
        {
            ShowError(Loc.Get("ErrorLoginAdaptation"), new InvalidDataException(Loc.Get("ServiceLoginMp4Only")));
            return null;
        }

        return destination;
    }

    private void PreviewPlayerMediaOpened(object sender, RoutedEventArgs e)
    {
        if (PreviewPlayer.Source is null) return;
        previewReady = true;
        PreviewErrorPanel.Visibility = Visibility.Collapsed;
        UpdatePreviewPosition();
        UpdatePlayerControls();
    }

    private void PreviewPlayerMediaEnded(object sender, RoutedEventArgs e)
    {
        if (!previewReady) return;
        if (loopPreview)
        {
            PreviewPlayer.Position = TimeSpan.Zero;
            PreviewPlayer.Play();
            previewPlaying = true;
        }
        else
        {
            PreviewPlayer.Pause();
            previewPlaying = false;
        }
        UpdatePreviewPosition();
        UpdatePlayerControls();
    }

    private void PreviewPlayerMediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (PreviewPlayer.Source is null) return;
        previewReady = false;
        previewPlaying = false;
        previewTimer.Stop();
        PreviewErrorPanel.Visibility = Visibility.Visible;
        UpdatePlayerControls();
        SetStatus(Loc.Format("ErrorLoginPreview", e.ErrorException?.Message ?? string.Empty));
    }

    private void MetadataTextChanged(object sender, TextChangedEventArgs e)
    {
        if (DescriptionTextBox is not null && ReferenceEquals(sender, DescriptionTextBox) && DescriptionTextBox.Text.Length > 160)
        {
            var caretIndex = DescriptionTextBox.CaretIndex;
            DescriptionTextBox.Text = DescriptionTextBox.Text[..160];
            DescriptionTextBox.CaretIndex = Math.Min(caretIndex, 160);
        }

        RefreshPackIdUi();
        MarkDirty();
    }

    private void LoadVideo(string path, bool updateStatus, bool markDirty)
    {
        var info = LoginPackExportService.ValidateVideoFile(path);
        videoSourcePath = path;
        currentMediaInfo = info;

        if (markDirty)
        {
            MarkDirty();
        }

        RefreshUi();
        StartPreview();

        if (updateStatus)
        {
            SetStatus(Loc.Format("LoginStatusLoaded", info.FileName));
        }
    }

    private void StartPreview()
    {
        if (!HasAssignedVideo() || exportStep || !IsVisible) return;
        StopPreview();
        try
        {
            PreviewPlayer.Source = new Uri(videoSourcePath!, UriKind.Absolute);
            PreviewPlayer.IsMuted = true;
            previewPlaying = true;
            PreviewPlayer.Play();
            previewTimer.Start();
            UpdatePlayerControls();
        }
        catch (Exception exception)
        {
            previewPlaying = false;
            PreviewErrorPanel.Visibility = Visibility.Visible;
            UpdatePlayerControls();
            SetStatus(Loc.Format("ErrorLoginPreview", exception.Message));
        }
    }

    private void StopPreview()
    {
        previewTimer.Stop();
        previewReady = false;
        previewPlaying = false;
        try
        {
            PreviewPlayer.Stop();
            PreviewPlayer.Close();
            PreviewPlayer.Source = null;
        }
        catch { }
        if (PreviewErrorPanel is not null) PreviewErrorPanel.Visibility = Visibility.Collapsed;
        UpdatePreviewPosition();
        UpdatePlayerControls();
    }

    private void RefreshUi()
    {
        var hasVideo = HasAssignedVideo();
        PreviewPlaceholder.Visibility = hasVideo ? Visibility.Collapsed : Visibility.Visible;
        PreviewSurface.Visibility = hasVideo ? Visibility.Visible : Visibility.Collapsed;
        ThemePreviewButton.IsEnabled = hasVideo;
        VideoOnlyButton.IsEnabled = hasVideo;
        UpdatePlayerControls();
        UpdatePreviewPosition();
        NotifyUi();
        ClearVideoButton.IsEnabled = hasVideo;

        if (!hasVideo || currentMediaInfo is null)
        {
            ReplaceVideoButton.Visibility = Visibility.Collapsed;
            SelectedFileTextBlock.Visibility = Visibility.Collapsed;
            SelectedFileInfoTextBlock.Visibility = Visibility.Collapsed;
            SelectedFileTextBlock.Text = Loc.Get("LoginPreviewStatusEmpty");
            SelectedFileInfoTextBlock.Text = Loc.Get("LoginDropHint");
            VideoCodecValueTextBlock.Text = "—";
            ResolutionValueTextBlock.Text = "—";
            DurationValueTextBlock.Text = "—";
            SizeValueTextBlock.Text = "—";
            AudioValueTextBlock.Text = "—";
            CompatibilityValueTextBlock.Text = "—";
            CompatibilityValueTextBlock.Foreground = Brushes.White;
            return;
        }

        ReplaceVideoButton.Visibility = Visibility.Visible;
        SelectedFileTextBlock.Visibility = Visibility.Visible;
        SelectedFileInfoTextBlock.Visibility = Visibility.Visible;
        SelectedFileTextBlock.Text = currentMediaInfo.FileName;
        SelectedFileInfoTextBlock.Text = string.Format(
            "{0}  •  {1}",
            currentMediaInfo.VideoCodecDisplay,
            Mp4InspectorService.FormatBytes(currentMediaInfo.FileSizeBytes));
        VideoCodecValueTextBlock.Text = currentMediaInfo.VideoCodecDisplay;
        ResolutionValueTextBlock.Text = currentMediaInfo.Width > 0 && currentMediaInfo.Height > 0
            ? $"{currentMediaInfo.Width} × {currentMediaInfo.Height}"
            : "—";
        DurationValueTextBlock.Text = Mp4InspectorService.FormatDuration(currentMediaInfo.Duration);
        SizeValueTextBlock.Text = Mp4InspectorService.FormatBytes(currentMediaInfo.FileSizeBytes);
        AudioValueTextBlock.Text = currentMediaInfo.HasAudioTrack
            ? string.IsNullOrWhiteSpace(currentMediaInfo.AudioCodecDisplay)
                ? Loc.Get("LoginSummaryAudioPresent")
                : string.Format(Loc.Get("LoginSummaryAudioPresentWithCodec"), currentMediaInfo.AudioCodecDisplay)
            : Loc.Get("LoginSummaryAudioNone");
        CompatibilityValueTextBlock.Text = Loc.Get("LoginFormatValidated");
        CompatibilityValueTextBlock.SetResourceReference(TextBlock.ForegroundProperty, "SuccessTextBrush");
    }

    private bool HasAssignedVideo()
    {
        return !string.IsNullOrWhiteSpace(videoSourcePath) && File.Exists(videoSourcePath);
    }

    private void EnsurePackId()
    {
        if (!string.IsNullOrWhiteSpace(currentPackId))
        {
            return;
        }

        currentPackId = CreatePackId(PackNameTextBox.Text);
        RefreshPackIdUi();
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
            slug = "custom-login-video-pack";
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
        var result = string.IsNullOrWhiteSpace(value) ? "LoginVideoPack" : value.Trim();
        foreach (var character in Path.GetInvalidFileNameChars())
        {
            result = result.Replace(character, '_');
        }

        return string.IsNullOrWhiteSpace(result) ? "LoginVideoPack" : result;
    }

    private static bool HasSupportedDroppedVideo(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop))
        {
            return false;
        }

        var files = data.GetData(DataFormats.FileDrop) as string[];
        return files is { Length: > 0 }
               && File.Exists(files[0])
               && string.Equals(Path.GetExtension(files[0]), ".mp4", StringComparison.OrdinalIgnoreCase);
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
            (OwnerWindow as PackCreatorWindow)?.ScheduleRecoveryDraft(".alpc", WriteProject);
        }
        NotifyUi();
    }

    private void SetStatus(string text)
    {
        StatusTextBlock.Text = text;
        statusTimer.Stop();
        statusTimer.Start();
    }

    private void ShowError(string message, Exception exception)
    {
        SetStatus(message + " " + exception.Message);
        CreatorDialog.Show(
            OwnerWindow,
            message + "\n\n" + exception.Message,
            "Aniki Pack Creator",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private static Brush BrushFromHex(string hex)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!;
        return new System.Windows.Media.SolidColorBrush(color);
    }

    public bool HasUnsavedChanges => isDirty;

    public bool ConfirmClose()
    {
        return ConfirmDiscardChanges();
    }

    public void Activate()
    {
        if (!exportStep && HasAssignedVideo())
        {
            StartPreview();
        }
    }

    public void Deactivate()
    {
        StopPreview();
    }

    public void OnHostClosed()
    {
        statusTimer.Stop();
        StopPreview();
    }

    private Window OwnerWindow => Window.GetWindow(this)
        ?? Application.Current.MainWindow
        ?? throw new InvalidOperationException(Loc.Get("CreatorHostMissing"));

    internal string? CommunityCoverPath => communityPreviewPath;

    private async void UsePreviewAsCoverClick(object sender, RoutedEventArgs e)
    {
        if (generatingCover || !previewReady || videoSourcePath is not { } source ||
            ThemeOverlay.Visibility != Visibility.Visible || OwnerWindow is not PackCreatorWindow shell)
            return;

        generatingCover = true;
        UpdatePlayerControls();
        var previousCover = communityPreviewPath;
        try
        {
            var position = PreviewPlayer.Position;
            if (PreviewPlayer.NaturalDuration.HasTimeSpan)
            {
                var lastFrame = PreviewPlayer.NaturalDuration.TimeSpan - TimeSpan.FromMilliseconds(50);
                if (position > lastFrame) position = lastFrame > TimeSpan.Zero ? lastFrame : TimeSpan.Zero;
            }

            var overlay = CommunityPreviewService.RenderSceneCover(ThemeOverlay);
            var frame = await Task.Run(() => LoginCoverFrameService.ReadFrameAsync(source, position));
            if (!IsLoaded || !string.Equals(source, videoSourcePath, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(previousCover, communityPreviewPath, StringComparison.OrdinalIgnoreCase))
                return;

            var cover = CommunityPreviewService.ComposeVideoCover(frame, overlay);
            SetCommunityPreview(shell.StoreCommunityCover(cover), generated: true);
        }
        catch (Exception exception)
        {
            if (IsLoaded && string.Equals(source, videoSourcePath, StringComparison.OrdinalIgnoreCase))
                ShowError(Loc.Get("ErrorCommunityPreview"), exception);
        }
        finally
        {
            generatingCover = false;
            UpdatePlayerControls();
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

        clearPreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(communityPreviewPath);
        RefreshPackIdUi();
        NotifyUi();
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

    private void RestoreFromZipClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges())
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogRestoreLoginZip"),
            Filter = Loc.Get("FilterLoginPackZip"),
            CheckFileExists = true
        };

        if (dialog.ShowDialog(OwnerWindow) != true)
        {
            return;
        }

        try
        {
            var restorePath = dialog.FileName;
            var restored = PackRestorePrompt.Run(OwnerWindow, restorePath, PackArchiveKind.Login);
            if (restored is null) return;
            var document = LoginPackProjectService.Load(restored.ProjectPath);

            suppressDirtyState = true;
            ShowStep(false);
            currentProjectPath = restored.ProjectPath;
            (OwnerWindow as PackCreatorWindow)?.RememberProject(restored.ProjectPath);
            currentPackId = document.PackId.Trim();
            PackNameTextBox.Text = document.PackName ?? string.Empty;
            AuthorTextBox.Text = document.Author ?? string.Empty;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;

            videoSourcePath = null;
            currentMediaInfo = null;
            StopPreview();
            if (!string.IsNullOrWhiteSpace(document.VideoSourcePath) && File.Exists(document.VideoSourcePath))
            {
                LoadVideo(document.VideoSourcePath, updateStatus: false, markDirty: false);
            }

            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".alpc");
            RefreshCommunityPreviewUi();
            SetStatus(Loc.Format(restored.Reused ? "StatusProjectOpened" : "StatusProjectRestored", Path.GetFileName(restored.ProjectPath)));
            RefreshUi();

            if (!restored.Reused) CreatorDialog.Show(
                OwnerWindow,
                Loc.Format("RestoreProjectSuccessMessage", restored.RestoreDirectory),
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
        var document = LoginPackProjectService.Load(projectPath);
        ShowStep(false);

        suppressDirtyState = true;
        try
        {
            currentProjectPath = projectPath;
            currentPackId = document.PackId.Trim();
            PackNameTextBox.Text = document.PackName ?? string.Empty;
            AuthorTextBox.Text = document.Author ?? string.Empty;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;

            videoSourcePath = null;
            currentMediaInfo = null;
            StopPreview();

            if (!string.IsNullOrWhiteSpace(document.VideoSourcePath) && File.Exists(document.VideoSourcePath))
            {
                LoadVideo(document.VideoSourcePath, updateStatus: false, markDirty: false);
            }

            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".alpc");
            RefreshCommunityPreviewUi();
            SetStatus(Loc.Format("StatusProjectRestored", Path.GetFileName(projectPath)));
            RefreshUi();
        }
        finally
        {
            suppressDirtyState = false;
        }
    }

    private bool ValidateCommunity(PackValidationOperation operation)
    {
        var result = PackValidationService.ValidateCommon(PackArchiveKind.Login,
            currentPackId, PackNameTextBox.Text, AuthorTextBox.Text,
            VersionTextBox.Text, DescriptionTextBox.Text, communityPreviewPath, operation);
        if (result.IsValid) return true;
        CreatorDialog.Show(OwnerWindow, PackValidationService.FormatErrors(result),
            Loc.Get(operation == PackValidationOperation.Publish
                ? "ValidationPublishBlockedTitle" : "ValidationExportBlockedTitle"),
            MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    public bool HasVideo => HasAssignedVideo() && currentMediaInfo is not null;
    public string ProjectDisplayName => (string.IsNullOrWhiteSpace(currentProjectPath)
        ? Loc.Get("VisualUntitledProject") : Path.GetFileNameWithoutExtension(currentProjectPath)) + (isDirty ? " *" : "");
    public string ContentReadyText => Loc.Get(HasVideo ? "LoginContentReady" : "LoginValidationSelectVideo");
    public sealed record ChecklistEntry(string Label, bool Ready, string Error);
    public IEnumerable<ChecklistEntry> CompatibilityChecklist
    {
        get
        {
            yield return new(Loc.Get("LoginCheckMp4"), HasVideo, string.Empty);
            yield return new(Loc.Get("LoginCheckSize"), HasVideo, string.Empty);
            yield return new(Loc.Get("LoginCheckCodec"), HasVideo, string.Empty);
        }
    }
    private void GoToMissingVideo()
    {
        ShowStep(false);
        SelectVideoClick(this, new RoutedEventArgs());
    }

    public IEnumerable<PackChecklistEntry> ExportChecklist
    {
        get
        {
            yield return new(Loc.Get("LoginVideoHeading"), HasVideo, Loc.Get("LoginValidationSelectVideo"),
                GoToMissingVideo);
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
        foreach (var name in new[] { nameof(HasVideo), nameof(ProjectDisplayName), nameof(ContentReadyText), nameof(CompatibilityChecklist), nameof(ExportChecklist), nameof(ExportMissingDetails), nameof(ExportDetailsReady) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private void UpdateStepStyles()
    {
        ContentStep.SetResourceReference(StyleProperty, exportStep ? "VisualStepComplete" : "VisualStepActive");
        ExportStep.SetResourceReference(StyleProperty, exportStep ? "VisualStepActive" : "VisualStep");
    }

    private void ShowStep(bool export)
    {
        bool next = export && HasVideo;
        if (next != exportStep)
        {
            WorkspaceScroll.ScrollToTop();
            exportStep = next;
            if (next) StopPreview();
            ContentWorkspace.Visibility = next ? Visibility.Collapsed : Visibility.Visible;
            ExportWorkspace.Visibility = next ? Visibility.Visible : Visibility.Collapsed;
            if (!next && HasVideo) StartPreview();
        }
        UpdateStepStyles();
        NotifyUi();
    }

    private void ChangeStep(object sender, RoutedEventArgs e) => ShowStep(sender is FrameworkElement { Tag: "Export" });

    private void ThemePreviewClick(object sender, RoutedEventArgs e) => SetPreviewMode(true);
    private void VideoOnlyClick(object sender, RoutedEventArgs e) => SetPreviewMode(false);
    private void SetPreviewMode(bool themed)
    {
        ThemeOverlay.Visibility = themed ? Visibility.Visible : Visibility.Collapsed;
        PreviewPlayer.Stretch = themed ? System.Windows.Media.Stretch.UniformToFill : System.Windows.Media.Stretch.Uniform;
        ThemePreviewButton.SetResourceReference(StyleProperty, themed ? "VisualPrimary" : "VisualAction");
        VideoOnlyButton.SetResourceReference(StyleProperty, themed ? "VisualAction" : "VisualPrimary");
    }

    private void UpdatePlayerControls()
    {
        if (PlayPauseButton is null) return;
        PlayPauseButton.IsEnabled = previewReady;
        RestartPreviewButton.IsEnabled = HasVideo;
        LoopButton.IsEnabled = HasVideo;
        FullscreenButton.IsEnabled = previewReady;
        UsePreviewAsCoverButton.IsEnabled = previewReady && !generatingCover;
        VideoSeek.IsEnabled = previewReady && PreviewPlayer.NaturalDuration.HasTimeSpan;
        PlayPauseButton.Content = previewPlaying ? "Ⅱ" : "▶";
        LoopButton.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty,
            loopPreview ? "AccentBrush" : "MutedTextBrush");
        System.Windows.Automation.AutomationProperties.SetName(LoopButton, Loc.Get(loopPreview ? "LoginLoopOn" : "LoginLoopOff"));
    }

    private static string FormatTime(TimeSpan time) => time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
    private void UpdatePreviewPosition()
    {
        if (VideoSeek is null || ElapsedText is null || TotalText is null) return;
        updatingPosition = true;
        try
        {
            var duration = previewReady && PreviewPlayer.NaturalDuration.HasTimeSpan ? PreviewPlayer.NaturalDuration.TimeSpan : currentMediaInfo?.Duration ?? TimeSpan.Zero;
            var position = previewReady ? PreviewPlayer.Position : TimeSpan.Zero;
            VideoSeek.Maximum = Math.Max(0.001, duration.TotalSeconds);
            if (!VideoSeek.IsMouseCaptureWithin)
                VideoSeek.Value = Math.Clamp(position.TotalSeconds, 0, VideoSeek.Maximum);
            ElapsedText.Text = FormatTime(position);
            TotalText.Text = FormatTime(duration);
        }
        finally { updatingPosition = false; }
    }
    private void VideoSeekChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (updatingPosition || !previewReady || !PreviewPlayer.NaturalDuration.HasTimeSpan) return;
        PreviewPlayer.Position = TimeSpan.FromSeconds(Math.Clamp(e.NewValue, 0, PreviewPlayer.NaturalDuration.TimeSpan.TotalSeconds));
        ElapsedText.Text = FormatTime(PreviewPlayer.Position);
    }
    private void PlayPauseClick(object sender, RoutedEventArgs e) => TogglePlayback();
    private void TogglePlayback()
    {
        if (!previewReady) return;
        if (previewPlaying) PreviewPlayer.Pause();
        else
        {
            if (PreviewPlayer.NaturalDuration.HasTimeSpan && PreviewPlayer.Position >= PreviewPlayer.NaturalDuration.TimeSpan - TimeSpan.FromMilliseconds(50))
                PreviewPlayer.Position = TimeSpan.Zero;
            PreviewPlayer.Play();
        }
        previewPlaying = !previewPlaying;
        UpdatePlayerControls();
    }
    private void LoopClick(object sender, RoutedEventArgs e)
    {
        loopPreview = !loopPreview;
        UpdatePlayerControls();
    }

    private void FullscreenClick(object sender, RoutedEventArgs e)
    {
        if (!previewReady) return;
        var host = new Grid { Background = Brushes.Black };
        var window = new Window
        {
            Owner = OwnerWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None, WindowState = WindowState.Maximized,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = Brushes.Black, Content = host
        };
        var hint = new TextBlock { Text = Loc.Get("LoginFullscreenHint"), Foreground = Brushes.White, Background = BrushFromHex("#99000000"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = System.Windows.VerticalAlignment.Top, Margin = new Thickness(0,14,0,0), Padding = new Thickness(10,6,10,6) };
        PreviewHost.Children.Remove(PreviewSurface);
        host.Children.Add(PreviewSurface);
        host.Children.Add(hint);
        var close = new Button
        {
            Content = Loc.Get("LoginExitFullscreen"), Style = (Style)FindResource("VisualAction"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = System.Windows.VerticalAlignment.Top, Margin = new Thickness(14)
        };
        close.Click += (_, _) => window.Close();
        host.Children.Add(close);
        window.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) { args.Handled = true; window.Close(); }
            else if (args.Key == Key.Space) { args.Handled = true; TogglePlayback(); }
        };
        try { window.ShowDialog(); }
        finally { host.Children.Remove(PreviewSurface); PreviewHost.Children.Insert(0, PreviewSurface); }
    }

    private static string? DroppedPreview(IDataObject data) => data.GetDataPresent(DataFormats.FileDrop)
        && data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files
        && File.Exists(files[0]) && new[] { ".jpg", ".jpeg", ".png" }.Contains(Path.GetExtension(files[0]), StringComparer.OrdinalIgnoreCase) ? files[0] : null;
    private void CommunityPreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedPreview(e.Data) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }
    private void CommunityPreviewDragLeave(object sender, DragEventArgs e) { }
    private void CommunityPreviewDrop(object sender, DragEventArgs e)
    {
        if (DroppedPreview(e.Data) is string path) SetCommunityPreview(path);
        e.Handled = true;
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
            SaveProject(true);
            e.Handled = true;
        }
    }


    internal bool HasCompleteDraft => !string.IsNullOrWhiteSpace(videoSourcePath);
    internal string? CompleteDraftId => currentPackId;

    internal CompletePackDraft? CaptureCompleteDraft(bool allowEmpty = false)
    {
        if (!allowEmpty && !HasCompleteDraft) return null;
        EnsurePackId();
        RefreshPackIdUi();
        return new CompletePackDraft
        {
            Kind = PackArchiveKind.Login, Id = currentPackId!, Name = PackNameTextBox.Text.Trim(),
            Author = AuthorTextBox.Text.Trim(), Version = VersionTextBox.Text.Trim(),
            Description = DescriptionTextBox.Text.Trim(), PreviewPath = communityPreviewPath,
            VideoPath = videoSourcePath
        };
    }

    internal void ShowCompleteDraftStep(bool metadata) => ShowStep(metadata);

    internal void LoadCompleteDraft(string path)
    {
        var document = LoginPackProjectService.Load(path);
        ShowStep(false);
        suppressDirtyState = true;
        try
        {
            currentProjectPath = null;
            currentPackId = document.PackId;
            PackNameTextBox.Text = document.PackName;
            AuthorTextBox.Text = document.Author;
            VersionTextBox.Text = document.Version;
            DescriptionTextBox.Text = document.Description;
            communityPreviewPath = document.CommunityPreviewPath;
            StopPreview();
            videoSourcePath = document.VideoSourcePath;
            currentMediaInfo = null;
            if (!string.IsNullOrWhiteSpace(videoSourcePath) && File.Exists(videoSourcePath))
            {
                try { currentMediaInfo = LoginPackExportService.ValidateVideoFile(videoSourcePath); }
                catch (Exception ex) { SetStatus(ex.Message); }
            }
            RefreshCommunityPreviewUi();
            RefreshUi();
        }
        finally { suppressDirtyState = false; }
        MarkDirty();
    }
}
