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
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Threading.Tasks;

namespace AnikiVisualPackCreator;

public partial class SoundPackWindow : UserControl, INotifyPropertyChanged
{

    private readonly MediaPlayer previewPlayer = new();
    private string? normalizedPreviewPath;
    private int previewGeneration;
    private readonly DispatcherTimer playerTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool isPreviewActive;
    private bool isPaused;
    private bool playingOriginal;
    private bool updatingSeek;
    private string nowPlaying = string.Empty;
    private string currentFilter = "all";
    private string audioSearch = string.Empty;
    private SoundPackSoundState? playingSound;
    private ImageSource? waveformImage;
    private CancellationTokenSource? waveformCancellation;
    private readonly System.Collections.Generic.Dictionary<SoundPackSoundState, CancellationTokenSource> durationRequests = new();
    private readonly SemaphoreSlim durationGate = new(2);
    private bool exportStep;
    private SoundPackSoundState? selectedSound;
    private string statusText = string.Empty;
    private string? currentProjectPath;
    private string? communityPreviewPath;
    private string currentPackId = string.Empty;
    private bool suppressDirtyState = true;
    private bool isDirty;

    public SoundPackWindow()
    {
        InitializeComponent();
        AdaptivePackLayout.Attach(this, WorkspaceScroll, ProjectSteps, ProjectNameLabel, ExportPreviewPanel, compact =>
        {
            SoundsPanel.Height = compact ? 590 : double.NaN;
            DockPanel.SetDock(AudioSearchPanel, compact ? Dock.Top : Dock.Right);
            AudioSearchPanel.Width = compact ? double.NaN : 230;
            AudioSearchPanel.Margin = compact ? new Thickness(0, 0, 0, 8) : new Thickness(12, 0, 0, 0);
            AudioOriginalColumnWidth = new GridLength(compact ? 52 : 132);
            AudioCustomColumnWidth = new GridLength(compact ? 158 : 280);
            OnPropertyChanged(nameof(AudioOriginalColumnWidth));
            OnPropertyChanged(nameof(AudioCustomColumnWidth));
        },
        (ContentWorkspace, [SoundsPanel, AudioSidebar]),
        (ExportWorkspace, [ExportMainPanel, ExportSidebar]));
        Unloaded += (_, _) => StopPreview();
        Loaded += (_, _) => { RefreshCommunityPreviewUi(); RefreshPackIdUi(); };
        Sounds = new ObservableCollection<SoundPackSoundState>(
            SoundPackSoundDefinition.All.Select(definition => new SoundPackSoundState(definition)));

        foreach (var sound in Sounds)
        {
            sound.PropertyChanged += SoundPropertyChanged;
        }

        SoundsView = CollectionViewSource.GetDefaultView(Sounds);
        SoundsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SoundPackSoundState.ContextName)));

        DataContext = this;
        SelectedSound = Sounds.FirstOrDefault();
        suppressDirtyState = false;
        isDirty = false;
        SoundsView.Filter = SoundMatchesFilter;
        playerTimer.Tick += (_, _) => UpdatePlayerPosition();
        previewPlayer.MediaOpened += (_, _) =>
        {
            if (!isPreviewActive) return;
            playerTimer.Interval = IsShortPreview
                ? TimeSpan.FromMilliseconds(100)
                : TimeSpan.FromMilliseconds(250);
            UpdatePlayerPosition();
        };
        previewPlayer.MediaEnded += (_, _) => StopPreview();
        previewPlayer.MediaFailed += (_, args) =>
        {
            if (!isPreviewActive) return;
            StopPreview();
            ShowError(Loc.Get("ErrorSoundPreview"), args.ErrorException ?? new InvalidOperationException());
        };
        ShowStep(false);
        RefreshSummary();
    }

    public ObservableCollection<SoundPackSoundState> Sounds { get; }
    public ICollectionView SoundsView { get; }

    public SoundPackSoundState? SelectedSound
    {
        get => selectedSound;
        set
        {
            if (ReferenceEquals(selectedSound, value))
            {
                return;
            }

            StopPreview();
            selectedSound = value;
            OnPropertyChanged();
        }
    }

    public string StatusText
    {
        get => statusText;
        private set
        {
            statusText = value;
            OnPropertyChanged();
        }
    }

    public string SelectedSoundCountText
    {
        get
        {
            var count = Sounds.Count(sound => sound.IsReady);
            var key = count == 0 ? "AudioCountZero" : count == 1 ? "AudioCountOne" : "SoundSelectedCountFormat";
            return Loc.Format(key, count, Sounds.Count);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public GridLength AudioOriginalColumnWidth { get; private set; } = new(132);
    public GridLength AudioCustomColumnWidth { get; private set; } = new(280);

    private void SelectSoundFromRowClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SoundPackSoundState sound })
        {
            SelectedSound = sound;
            SelectSoundClick(sender, e);
        }
    }

    private void PreviewSoundFromRowClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SoundPackSoundState sound })
        {
            SelectedSound = sound;
            PreviewSoundClick(sender, e);
        }
    }

    private void SelectSoundClick(object sender, RoutedEventArgs e)
    {
        if (SelectedSound is null || !SelectedSound.CanCustomize)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = Loc.Format(SelectedSound.IsMusic ? "DialogSelectSourceMusic" : "DialogSelectSourceSound", SelectedSound.DisplayName),
            Filter = Loc.Get(SelectedSound.IsMusic ? "FilterMp3Files" : "FilterWaveFiles"),
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(OwnerWindow) == true)
        {
            SetSelectedSource(dialog.FileName);
        }
    }

    private void ClearSoundClick(object sender, RoutedEventArgs e)
    {
        if (SelectedSound is null)
        {
            return;
        }

        StopPreview();
        SelectedSound.SourcePath = null;
        StatusText = Loc.Format("SoundStatusCleared", SelectedSound.DisplayName);
    }

    private void PreviewSoundClick(object sender, RoutedEventArgs e)
    {
        var sound = SelectedSound;
        if (sound?.IsReady != true) return;
        if (ToggleCurrentPreview(sound, original: false)) return;

        StopPreview();
        var generation = previewGeneration;
        var sourcePath = sound.SourcePath!;
        string? temporaryPath = null;
        try
        {
            StatusText = Loc.Format("SoundStatusNormalizingMusic", sound.DisplayName);
            temporaryPath = ProcessingWindow.Run<string>(OwnerWindow,
                Loc.Format("SoundStatusNormalizingMusic", sound.DisplayName),
                _ =>
                {
                    var path = AudioProcessingService.CreateNormalizedCopy(sourcePath, sound.TargetPath);
                    if (ProcessingWindow.CurrentCancellation.IsCancellationRequested)
                    {
                        AudioProcessingService.DeleteTemporaryFile(path);
                        ProcessingWindow.CheckCancellation();
                    }
                    return path;
                }, allowCancel: true);

            if (generation != previewGeneration || !ReferenceEquals(sound, SelectedSound) ||
                sound.SourcePath != sourcePath) return;

            normalizedPreviewPath = temporaryPath;
            temporaryPath = null;
            BeginPlayback(normalizedPreviewPath ?? sourcePath, sound, Loc.Get("AudioCustom"), original: false);
            StatusText = Loc.Format("SoundStatusPreviewing", sound.DisplayName);
        }
        catch (OperationCanceledException)
        {
            StatusText = Loc.Get("ProcessingCancelled");
        }
        catch (Exception exception)
        {
            if (generation == previewGeneration)
            {
                StopPreview();
                ShowError(Loc.Get("ErrorSoundPreview"), exception);
            }
        }
        finally
        {
            AudioProcessingService.DeleteTemporaryFile(temporaryPath);
        }
    }

    private void SoundDropAreaDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasSupportedDroppedAudio(e.Data, SelectedSound) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void SoundDropAreaDrop(object sender, DragEventArgs e)
    {
        if (!HasSupportedDroppedAudio(e.Data, SelectedSound))
        {
            return;
        }

        var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
        SetSelectedSource(files[0]);
        e.Handled = true;
    }

    private void SetSelectedSource(string path)
    {
        if (SelectedSound is null)
        {
            return;
        }

        try
        {
            var previousPath = SelectedSound.SourcePath;
            SelectedSound.SourcePath = path;
            try
            {
                SoundPackExportService.ValidateAudioFile(SelectedSound);
            }
            catch
            {
                SelectedSound.SourcePath = previousPath;
                throw;
            }

            StopPreview();
            StatusText = Loc.Format("SoundStatusLoaded", Path.GetFileName(path), SelectedSound.DisplayName);
            var qualityWarnings = MediaQualityService.GetAudioWarnings(SelectedSound);
            if (qualityWarnings.Count > 0)
                CreatorDialog.Show(OwnerWindow, string.Join(Environment.NewLine, qualityWarnings),
                    Loc.Get("ValidationWarningsTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get(SelectedSound.IsMusic ? "ErrorUnsupportedMusic" : "ErrorUnsupportedSound"), exception);
        }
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
            StopPreview();
            currentPackId = string.Empty;
            PackNameTextBox.Text = string.Empty;
            AuthorTextBox.Text = string.Empty;
            VersionTextBox.Text = Loc.Get("DefaultVersion");
            DescriptionTextBox.Text = string.Empty;
            communityPreviewPath = null;
            RefreshCommunityPreviewUi();
            RefreshPackIdUi();

            PrepareLegacySound(null);
            foreach (var sound in Sounds)
            {
                sound.SourcePath = null;
            }

            currentProjectPath = null;
            SelectedSound = Sounds.FirstOrDefault();
            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".aspc");
            ShowStep(false);
            StatusText = Loc.Get("SoundStatusNewProject");
            RefreshSummary();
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
            Title = Loc.Get("DialogOpenSoundProject"),
            Filter = PackCreatorWindow.ProjectFilter("FilterOpenSoundProject"),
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
            var document = SoundPackProjectService.Load(projectPath);
            suppressDirtyState = true;
            StopPreview();

            PrepareLegacySound(document);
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

            foreach (var sound in Sounds)
            {
                var saved = document.Sounds.FirstOrDefault(item =>
                    string.Equals(item.Key, sound.Key, StringComparison.OrdinalIgnoreCase));
                sound.SourcePath = saved?.SourcePath;
            }

            currentProjectPath = recovery ? null : projectPath;
            if (!recovery)
            {
                (OwnerWindow as PackCreatorWindow)?.RememberProject(projectPath);
                (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(Path.GetExtension(projectPath));
            }
            isDirty = recovery || upgradedLegacyProject;
            SelectedSound = Sounds.FirstOrDefault();
            ShowStep(false);
            StatusText = recovery ? Loc.Get("RecoveryStatus") : upgradedLegacyProject
                ? Loc.Format("SoundStatusLegacyProjectUpgraded", Path.GetFileName(projectPath))
                : Loc.Format("StatusProjectOpened", Path.GetFileName(projectPath));
            RefreshSummary();
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorSoundProjectOpen"), exception);
        }
        finally
        {
            suppressDirtyState = false;
        }
    }

    internal void WriteProject(string path)
    {
        SoundPackProjectService.Save(
            path,
            currentPackId,
            PackNameTextBox.Text,
            AuthorTextBox.Text,
            VersionTextBox.Text,
            DescriptionTextBox.Text,
            communityPreviewPath,
            Sounds);
    }

    private void SaveProjectClick(object sender, RoutedEventArgs e)
    {
        SaveProject(false);
    }

    private void OfferProjectSave(string exportFolder) =>
        ProjectSaveOffer.AfterExport(OwnerWindow, currentProjectPath, isDirty, exportFolder, PackNameTextBox.Text, ".aspc",
            target => SaveProject(forceChoosePath: false, targetPath: target));

    private bool SaveProject(bool forceChoosePath, string? targetPath = null)
    {
        var path = targetPath ?? (forceChoosePath ? null : currentProjectPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            var dialog = new SaveFileDialog
            {
                Title = Loc.Get("DialogSaveSoundProject"),
                Filter = Loc.Get("FilterSaveSoundProject"),
                DefaultExt = ".aspc",
                AddExtension = true,
                FileName = MakeSafeFileName(PackNameTextBox.Text) + ".aspc"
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
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".aspc");
            RefreshSummary();
            StatusText = Loc.Format("StatusProjectSaved", Path.GetFileName(path));
            return true;
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorSoundProjectSave"), exception);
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
        await PlaynitePackImport.ImportAsync(OwnerWindow, PackArchiveKind.Sound, GenerateZip, status => StatusText = status);
    }

    private void GenerateZip(string destinationPath)
    {
        StopPreview();
        var packId = currentPackId!;
        var name = PackNameTextBox.Text;
        var author = AuthorTextBox.Text;
        var version = VersionTextBox.Text;
        var description = DescriptionTextBox.Text;
        var preview = communityPreviewPath;
        var payload = Sounds.ToArray();
        var total = Sounds.Count(sound => sound.IsReady);
        ProcessingWindow.Run(OwnerWindow, Loc.Get("SoundStatusGeneratingPack"), report =>
            SoundPackExportService.Export(
                destinationPath, packId, name, author, version, description, preview,
                payload,
                (step, assetName) => ProcessingWindow.ReportItem(report, assetName, step, total)), allowCancel: true);
    }

    private async void TestInThemeClick(object sender, RoutedEventArgs e)
    {
        var sounds = Sounds.Where(sound => sound.IsReady).ToArray();
        if (sounds.Length == 0) return;
        StopPreview();
        await PlayniteLoginPreview.TestPackAsync(OwnerWindow, PackArchiveKind.Sound,
            directory => ProcessingWindow.Run(OwnerWindow, Loc.Get("PackThemeTestStarting"), report =>
            {
                for (var index = 0; index < sounds.Length; index++)
                {
                    var sound = sounds[index];
                    ProcessingWindow.ReportItem(report, sound.DisplayName, index + 1, sounds.Length);
                    using var output = File.Create(Path.Combine(directory, Path.GetFileName(sound.TargetPath)));
                    SoundPackExportService.WriteAudio(sound, output);
                }
            }, allowCancel: true),
            status => StatusText = status);
    }

    private void ExportZipClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateExport()) return;

        var dialog = new SaveFileDialog
        {
            Title = Loc.Get("DialogExportSoundPack"),
            Filter = Loc.Get("FilterSoundPackZip"),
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

            StatusText = Loc.Format("SoundStatusPackExported", Path.GetFileName(dialog.FileName));
            OfferProjectSave(Path.GetDirectoryName(dialog.FileName)!);
            ProcessingWindow.ShowExportCompleted(OwnerWindow, dialog.FileName);
        }
        catch (OperationCanceledException)
        {
            StatusText = Loc.Get("ProcessingCancelled");
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorSoundPackExport"), exception);
        }
    }


    private void ShareCommunityPackClick(object sender, RoutedEventArgs e)
    {
        const string submissionUrl = "https://github.com/Mike-Aniki/AnikiCommunityPacks/issues/new?template=sound-pack-submission.yml";

        NormalizeMetadataFields();
        EnsurePackId();
        if (!ValidateProject() || !ValidateCommunity(PackValidationOperation.Publish))
        {
            return;
        }

        try
        {
            StopPreview();
            var packId = currentPackId!;
            var name = PackNameTextBox.Text;
            var author = AuthorTextBox.Text;
            var version = VersionTextBox.Text;
            var description = DescriptionTextBox.Text;
            var preview = communityPreviewPath;
            var payload = Sounds.ToArray();
            var total = Sounds.Count(sound => sound.IsReady);
            CommunitySubmissionService.PrepareAndOpen(
                OwnerWindow,
                new CommunitySubmissionContext
                {
                    PackId = currentPackId,
                    Kind = PackArchiveKind.Sound,
                    PackName = PackNameTextBox.Text,
                    Author = AuthorTextBox.Text,
                    Version = VersionTextBox.Text
                },
                submissionUrl,
                destination => ProcessingWindow.Run(OwnerWindow, Loc.Get("SoundStatusGeneratingPack"), report =>
                    SoundPackExportService.Export(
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

    private bool ValidateProject()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(PackNameTextBox.Text))
        {
            errors.Add(Loc.Get("SoundValidationEnterPackName"));
        }

        if (string.IsNullOrWhiteSpace(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("SoundValidationEnterVersion"));
        }
        else if (!IsValidPackVersion(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("ValidationInvalidVersion"));
        }

        var selected = Sounds.Where(sound => sound.IsReady).ToList();
        if (selected.Count == 0)
        {
            errors.Add(Loc.Get("SoundValidationAtLeastOne"));
        }

        if (errors.Count == 0)
        {
            StatusText = Loc.Format("SoundStatusProjectValid", selected.Count);
            return true;
        }

        StatusText = Loc.Get("StatusValidationFailed");
        CreatorDialog.Show(
            OwnerWindow,
            string.Join("\n\n", errors),
            Loc.Get("SoundValidationIncompleteTitle"),
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        return false;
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
        RefreshSummary();
    }

    private void SoundPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SoundPackSoundState.SourcePath)) return;
        MarkDirty();
        RefreshSummary();
        if (sender is SoundPackSoundState sound) _ = UpdateSourceDurationAsync(sound);
        if (!string.IsNullOrWhiteSpace(audioSearch)) SoundsView?.Refresh();
    }

    private async Task UpdateSourceDurationAsync(SoundPackSoundState sound)
    {
        if (durationRequests.Remove(sound, out var previous)) previous.Cancel();
        var path = sound.SourcePath;
        sound.SourceDurationText = string.Empty;
        if (!sound.IsReady || path is null) return;
        var cancellation = new CancellationTokenSource();
        durationRequests[sound] = cancellation;
        try
        {
            await durationGate.WaitAsync(cancellation.Token);
            TimeSpan? duration;
            try
            {
                duration = await Task.Run(() => AudioPreviewAnalysisService.ReadDurationAsync(path, cancellation.Token), cancellation.Token);
            }
            finally { durationGate.Release(); }
            if (!cancellation.IsCancellationRequested && sound.SourcePath == path && duration.HasValue)
                sound.SourceDurationText = duration.Value.TotalSeconds < 60
                    ? $"{duration.Value.TotalSeconds:0.##} s" : FormatTime(duration.Value);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
        finally
        {
            if (durationRequests.TryGetValue(sound, out var active) && ReferenceEquals(active, cancellation))
                durationRequests.Remove(sound);
            cancellation.Dispose();
        }
    }

    private void RefreshSummary()
    {
        if (Sounds is null) return;
        foreach (var property in new[] { nameof(SelectedSoundCountText), nameof(HasAudio), nameof(AudioExportHint), nameof(ProjectDisplayName), nameof(ExportChecklist), nameof(ExportMissingDetails), nameof(ExportDetailsReady), nameof(AllFilterText), nameof(InterfaceFilterText), nameof(EventFilterText), nameof(MusicFilterText) })
            OnPropertyChanged(property);
        if (exportStep && !HasAudio) ShowStep(false);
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
            slug = "custom-sound-pack";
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

    private static string MakeSafeFileName(string value)
    {
        var result = string.IsNullOrWhiteSpace(value) ? "SoundPack" : value.Trim();
        foreach (var character in Path.GetInvalidFileNameChars())
        {
            result = result.Replace(character, '_');
        }

        return string.IsNullOrWhiteSpace(result) ? "SoundPack" : result;
    }

    private static bool HasSupportedDroppedAudio(IDataObject data, SoundPackSoundState? selectedSound)
    {
        if (selectedSound is null || !selectedSound.CanCustomize || !data.GetDataPresent(DataFormats.FileDrop))
        {
            return false;
        }

        var files = data.GetData(DataFormats.FileDrop) as string[];
        if (files is not { Length: > 0 } || !File.Exists(files[0]))
        {
            return false;
        }

        return AudioProcessingService.IsSupportedSource(files[0]);
    }

    private void StopPreview()
    {
        previewGeneration++;
        waveformCancellation?.Cancel();
        waveformCancellation = null;
        waveformImage = null;
        OnPropertyChanged(nameof(WaveformImage));
        if (playingSound is not null)
        {
            playingSound.IsPlaying = false;
            playingSound.IsOriginalPlaying = false;
            playingSound.IsCustomPlaying = false;
        }
        playingSound = null;
        try
        {
            previewPlayer.Stop();
            previewPlayer.Close();
        }
        catch
        {
        }
        finally
        {
            AudioProcessingService.DeleteTemporaryFile(normalizedPreviewPath);
            normalizedPreviewPath = null;
            playerTimer.Stop();
            isPreviewActive = false;
            isPaused = false;
            playingOriginal = false;
            nowPlaying = string.Empty;
            if (SeekSlider is not null)
            {
                updatingSeek = true;
                SeekSlider.Value = 0;
                SeekSlider.IsEnabled = false;
                updatingSeek = false;
            }
            if (PauseButton is not null)
            {
                PauseButton.IsEnabled = false;
            }
            NotifyPlayer();
        }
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
            (OwnerWindow as PackCreatorWindow)?.ScheduleRecoveryDraft(".aspc", WriteProject);
            OnPropertyChanged(nameof(ProjectDisplayName));
        }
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

    public bool ConfirmClose()
    {
        return ConfirmDiscardChanges();
    }

    public void Deactivate()
    {
        StopPreview();
    }

    public void OnHostClosed()
    {
        StopPreview();
    }

    private Window OwnerWindow => Window.GetWindow(this)
        ?? Application.Current.MainWindow
        ?? throw new InvalidOperationException(Loc.Get("CreatorHostMissing"));

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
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

    private void SetCommunityPreview(string path)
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
            : Path.GetFileName(communityPreviewPath);

        clearPreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(communityPreviewPath);
        RefreshPackIdUi();
        RefreshSummary();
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

    private bool TryResolveProjectSoundSources(
        SoundPackProjectDocument document,
        out Dictionary<string, string?> resolvedSources,
        out bool upgradedLegacySoundLayout)
    {
        resolvedSources = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        upgradedLegacySoundLayout = false;
        PrepareLegacySound(document);

        foreach (var sound in Sounds)
        {
            var saved = document.Sounds.FirstOrDefault(item =>
                string.Equals(item.Key, sound.Key, StringComparison.OrdinalIgnoreCase));
            resolvedSources[sound.Key] = saved?.SourcePath;
        }

        return true;
    }

    private void RestoreFromZipClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges())
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogRestoreSoundZip"),
            Filter = Loc.Get("FilterSoundPackZip"),
            CheckFileExists = true
        };

        if (dialog.ShowDialog(OwnerWindow) != true)
        {
            return;
        }

        try
        {
            var restorePath = dialog.FileName;
            var restored = PackRestorePrompt.Run(OwnerWindow, restorePath, PackArchiveKind.Sound);
            if (restored is null) return;
            var document = SoundPackProjectService.Load(restored.ProjectPath);
            if (!TryResolveProjectSoundSources(document, out var resolvedSources, out _))
            {
                return;
            }

            suppressDirtyState = true;
            StopPreview();
            currentPackId = document.PackId.Trim();
            PackNameTextBox.Text = document.PackName;
            AuthorTextBox.Text = document.Author;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;
            RefreshCommunityPreviewUi();

            foreach (var sound in Sounds)
            {
                sound.SourcePath = resolvedSources.GetValueOrDefault(sound.Key);
            }

            currentProjectPath = restored.ProjectPath;
            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".aspc");
            SelectedSound = Sounds.FirstOrDefault();
            ShowStep(false);
            StatusText = Loc.Format(restored.Reused ? "StatusProjectOpened" : "StatusProjectRestored", Path.GetFileName(restored.ProjectPath));
            RefreshSummary();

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
        var document = SoundPackProjectService.Load(projectPath);
        if (!TryResolveProjectSoundSources(document, out var resolvedSources, out _))
        {
            throw new InvalidDataException($"Unable to resolve restored Sound Pack sources: {projectPath}");
        }

        suppressDirtyState = true;
        try
        {
            StopPreview();
            currentPackId = document.PackId.Trim();
            PackNameTextBox.Text = document.PackName;
            AuthorTextBox.Text = document.Author;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;
            RefreshCommunityPreviewUi();

            foreach (var sound in Sounds)
            {
                sound.SourcePath = resolvedSources.GetValueOrDefault(sound.Key);
            }

            currentProjectPath = projectPath;
            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".aspc");
            SelectedSound = Sounds.FirstOrDefault();
            ShowStep(false);
            StatusText = Loc.Format("StatusProjectRestored", Path.GetFileName(projectPath));
            RefreshSummary();
        }
        finally
        {
            suppressDirtyState = false;
        }
    }

    private bool ValidateCommunity(PackValidationOperation operation)
    {
        var result = PackValidationService.ValidateCommon(PackArchiveKind.Sound,
            currentPackId, PackNameTextBox.Text, AuthorTextBox.Text,
            VersionTextBox.Text, DescriptionTextBox.Text, communityPreviewPath, operation);
        if (result.IsValid) return true;
        CreatorDialog.Show(OwnerWindow, PackValidationService.FormatErrors(result),
            Loc.Get(operation == PackValidationOperation.Publish
                ? "ValidationPublishBlockedTitle" : "ValidationExportBlockedTitle"),
            MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    public bool HasAudio => Sounds?.Any(sound => sound.IsReady) == true;
    public string ProjectDisplayName => (string.IsNullOrWhiteSpace(currentProjectPath)
        ? Loc.Get("VisualUntitledProject") : Path.GetFileNameWithoutExtension(currentProjectPath)) + (isDirty ? " *" : "");
    public string AudioExportHint => Loc.Get(HasAudio ? "AudioCanExport" : "SoundValidationAtLeastOne");
    private void GoToMissingAudio()
    {
        ShowStep(false);
        if (SelectedSound?.CanCustomize != true)
            SelectedSound = Sounds.FirstOrDefault(sound => sound.CanCustomize);
        SelectSoundClick(this, new RoutedEventArgs());
    }

    public IEnumerable<PackChecklistEntry> ExportChecklist
    {
        get
        {
            yield return new(Loc.Get("AudioAtLeastOne"), HasAudio, Loc.Get("SoundValidationAtLeastOne"),
                GoToMissingAudio);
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

    private void ShowStep(bool export)
    {
        var next = export && HasAudio;
        if (exportStep != next) WorkspaceScroll.ScrollToTop();
        exportStep = next;
        StopPreview();
        ContentWorkspace.Visibility = exportStep ? Visibility.Collapsed : Visibility.Visible;
        ExportWorkspace.Visibility = exportStep ? Visibility.Visible : Visibility.Collapsed;
        ContentStep.SetResourceReference(StyleProperty, exportStep ? "VisualStepComplete" : "VisualStepActive");
        ExportStep.SetResourceReference(StyleProperty, exportStep ? "VisualStepActive" : "VisualStep");
    }

    private void ChangeStep(object sender, RoutedEventArgs e) => ShowStep(sender is FrameworkElement { Tag: "Export" });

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

    private void PrepareLegacySound(SoundPackProjectDocument? document)
    {
        var old = Sounds.FirstOrDefault(sound => sound.Key == "warning");
        var saved = document?.Sounds.FirstOrDefault(item => string.Equals(item.Key, "warning", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.SourcePath));
        if (old is not null)
        {
            old.PropertyChanged -= SoundPropertyChanged;
            Sounds.Remove(old);
        }
        if (saved is not null)
        {
            var state = new SoundPackSoundState(SoundPackSoundDefinition.LegacyWarning);
            state.PropertyChanged += SoundPropertyChanged;
            Sounds.Add(state);
        }
    }

    private static bool InCategory(SoundPackSoundState sound, string category) => category switch
    {
        "interface" => sound.CategoryName == Loc.Get("SoundCategory_Interface"),
        "events" => sound.CategoryName == Loc.Get("SoundCategory_Events"),
        "music" => sound.IsMusic,
        _ => true
    };

    private string FilterLabel(string label, string category)
    {
        var items = Sounds.Where(sound => InCategory(sound, category)).ToArray();
        return $"{Loc.Get(label)} · {items.Count(sound => sound.IsReady)}/{items.Length}";
    }

    public string AllFilterText => FilterLabel("AudioAll", "all");
    public string InterfaceFilterText => FilterLabel("AudioInterface", "interface");
    public string EventFilterText => FilterLabel("AudioEvents", "events");
    public string MusicFilterText => FilterLabel("AudioMusic", "music");

    private bool SoundMatchesFilter(object item) => item is SoundPackSoundState sound && InCategory(sound, currentFilter) &&
        (string.IsNullOrWhiteSpace(audioSearch) || sound.DisplayName.Contains(audioSearch, StringComparison.CurrentCultureIgnoreCase) ||
            sound.Description.Contains(audioSearch, StringComparison.CurrentCultureIgnoreCase) ||
            sound.TargetPath.Contains(audioSearch, StringComparison.OrdinalIgnoreCase) ||
            (sound.IsReady && sound.SourceFileName.Contains(audioSearch, StringComparison.CurrentCultureIgnoreCase)));

    private void AudioSearchChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        audioSearch = AudioSearchBox?.Text.Trim() ?? string.Empty;
        SoundsView?.Refresh();
    }

    private void FilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string filter } button) return;
        currentFilter = filter;
        SoundsView.Refresh();
        foreach (var item in new[] { AllFilter, InterfaceFilter, EventFilter, MusicFilter })
            item.SetResourceReference(StyleProperty, ReferenceEquals(item, button) ? "AudioFilterActive" : "AudioFilter");
    }

    private void RowDragOver(object sender, DragEventArgs e)
    {
        var sound = (sender as FrameworkElement)?.DataContext as SoundPackSoundState;
        e.Effects = HasSupportedDroppedAudio(e.Data, sound) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private void RowDrop(object sender, DragEventArgs e)
    {
        var sound = (sender as FrameworkElement)?.DataContext as SoundPackSoundState;
        if (!HasSupportedDroppedAudio(e.Data, sound)) return;
        SelectedSound = sound;
        SetSelectedSource(((string[])e.Data.GetData(DataFormats.FileDrop)!)[0]);
        e.Handled = true;
    }
    private void ClearSoundFromRowClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: SoundPackSoundState sound }) return;
        SelectedSound = sound;
        ClearSoundClick(sender, e);
        if (!sound.CanCustomize)
        {
            sound.PropertyChanged -= SoundPropertyChanged;
            Sounds.Remove(sound);
            SelectedSound = Sounds.FirstOrDefault();
            RefreshSummary();
        }
    }

    public bool IsPreviewActive => isPreviewActive;
    public string NowPlayingTitle => isPreviewActive ? playingSound?.DisplayName ?? string.Empty : Loc.Get("AudioNothingPlaying");
    public string NowPlayingSource => isPreviewActive ? nowPlaying : string.Empty;
    public bool IsPaused => isPaused;
    public string PlayerActionText => Loc.Get(isPaused ? "AudioResume" : "AudioPause");
    public ImageSource? WaveformImage => waveformImage;
    public double PlaybackProgress => isPreviewActive && SeekSlider is not null && SeekSlider.Maximum > 0
        ? Math.Clamp(SeekSlider.Value / SeekSlider.Maximum, 0, 1) : 0;
    private bool IsShortPreview => isPreviewActive && previewPlayer.NaturalDuration.HasTimeSpan
        && previewPlayer.NaturalDuration.TimeSpan.TotalSeconds < 10;
    public string PositionText => isPreviewActive ? FormatPreviewTime(previewPlayer.Position) : "0:00";
    public string DurationText => isPreviewActive && previewPlayer.NaturalDuration.HasTimeSpan
        ? FormatPreviewTime(previewPlayer.NaturalDuration.TimeSpan) : "0:00";
    private string FormatPreviewTime(TimeSpan time) => IsShortPreview
        ? $"{Math.Max(0, time.TotalSeconds):0.0} s"
        : FormatTime(time);
    private static string FormatTime(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    private void NotifyPlayer()
    {
        foreach (var property in new[] { nameof(IsPreviewActive), nameof(NowPlayingTitle), nameof(NowPlayingSource), nameof(PositionText), nameof(DurationText), nameof(IsPaused), nameof(PlayerActionText), nameof(PlaybackProgress) }) OnPropertyChanged(property);
    }
    private void BeginPlayback(string path, SoundPackSoundState sound, string label, bool original)
    {
        nowPlaying = label;
        playingSound = sound;
        playingOriginal = original;
        playingSound.IsPlaying = true;
        isPreviewActive = true;
        isPaused = false;
        RefreshRowPlaybackState();
        previewPlayer.Open(new Uri(Path.GetFullPath(path), UriKind.Absolute));
        previewPlayer.Volume = VolumeSlider.Value;
        previewPlayer.Play();
        PauseButton.IsEnabled = true;
        playerTimer.Interval = TimeSpan.FromMilliseconds(250);
        playerTimer.Start();
        NotifyPlayer();
        _ = LoadWaveformAsync(path);
    }
    private async Task LoadWaveformAsync(string path)
    {
        var cancellation = new CancellationTokenSource();
        waveformCancellation = cancellation;
        var generation = previewGeneration;
        var isTemporary = string.Equals(path, normalizedPreviewPath, StringComparison.OrdinalIgnoreCase);
        try
        {
            var bytes = await Task.Run(() => AudioPreviewAnalysisService.RenderWaveformAsync(path, cancellation.Token), cancellation.Token);
            if (cancellation.IsCancellationRequested || generation != previewGeneration || !isPreviewActive || bytes.Length == 0) return;
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            waveformImage = bitmap;
            OnPropertyChanged(nameof(WaveformImage));
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
        finally
        {
            if (ReferenceEquals(waveformCancellation, cancellation)) waveformCancellation = null;
            cancellation.Dispose();
            if (generation != previewGeneration && isTemporary)
                AudioProcessingService.DeleteTemporaryFile(path);
        }
    }

    private void PreviewOriginalClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: SoundPackSoundState sound }) return;
        if (ToggleCurrentPreview(sound, original: true)) return;
        SelectedSound = sound;
        StopPreview();
        try
        {
            var name = Path.GetFileName(sound.TargetPath);
            using var stream = typeof(SoundPackWindow).Assembly.GetManifestResourceStream("AnikiPackCreator.OriginalAudio." + name)
                ?? throw new FileNotFoundException(name);
            normalizedPreviewPath = Path.Combine(Path.GetTempPath(), "AnikiOriginal-" + Guid.NewGuid().ToString("N") + Path.GetExtension(name));
            using (var file = File.Create(normalizedPreviewPath)) stream.CopyTo(file);
            BeginPlayback(normalizedPreviewPath, sound, Loc.Get("AudioOriginal"), original: true);
        }
        catch (Exception exception)
        {
            StopPreview();
            ShowError(Loc.Get("ErrorSoundPreview"), exception);
        }
    }
    private void UpdatePlayerPosition()
    {
        if (!isPreviewActive) return;
        if (previewPlayer.NaturalDuration.HasTimeSpan && !SeekSlider.IsMouseCaptureWithin)
        {
            updatingSeek = true;
            SeekSlider.Maximum = Math.Max(0.01, previewPlayer.NaturalDuration.TimeSpan.TotalSeconds);
            SeekSlider.Value = Math.Clamp(previewPlayer.Position.TotalSeconds, 0, SeekSlider.Maximum);
            SeekSlider.IsEnabled = true;
            updatingSeek = false;
        }
        NotifyPlayer();
    }
    private void SeekChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!updatingSeek && isPreviewActive && previewPlayer.NaturalDuration.HasTimeSpan)
        {
            previewPlayer.Position = TimeSpan.FromSeconds(e.NewValue);
            OnPropertyChanged(nameof(PlaybackProgress));
            OnPropertyChanged(nameof(PositionText));
        }
    }
    private void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => previewPlayer.Volume = e.NewValue;
    private bool ToggleCurrentPreview(SoundPackSoundState sound, bool original)
    {
        if (!isPreviewActive || !ReferenceEquals(playingSound, sound) || playingOriginal != original)
            return false;
        TogglePause();
        return true;
    }

    private void RefreshRowPlaybackState()
    {
        if (playingSound is null) return;
        playingSound.IsOriginalPlaying = isPreviewActive && !isPaused && playingOriginal;
        playingSound.IsCustomPlaying = isPreviewActive && !isPaused && !playingOriginal;
    }

    private void TogglePause()
    {
        if (!isPreviewActive) return;
        if (isPaused) previewPlayer.Play(); else previewPlayer.Pause();
        isPaused = !isPaused;
        RefreshRowPlaybackState();
        NotifyPlayer();
    }

    private void PauseClick(object sender, RoutedEventArgs e) => TogglePause();
    private void RestartClick(object sender, RoutedEventArgs e)
    {
        if (!isPreviewActive) return;
        previewPlayer.Position = TimeSpan.Zero;
        UpdatePlayerPosition();
    }
    private void StopClick(object sender, RoutedEventArgs e) => StopPreview();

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

    internal bool HasCompleteDraft => Sounds.Any(a => !string.IsNullOrWhiteSpace(a.SourcePath));
    internal string? CompleteDraftId => currentPackId;

    internal CompletePackDraft? CaptureCompleteDraft(bool allowEmpty = false)
    {
        if (!allowEmpty && !HasCompleteDraft) return null;
        EnsurePackId();
        RefreshPackIdUi();
        return new CompletePackDraft
        {
            Kind = PackArchiveKind.Sound, Id = currentPackId!, Name = PackNameTextBox.Text.Trim(),
            Author = AuthorTextBox.Text.Trim(), Version = VersionTextBox.Text.Trim(),
            Description = DescriptionTextBox.Text.Trim(), PreviewPath = communityPreviewPath,
            Sounds = Sounds.Select(a => new SoundPackSoundProjectState { Key = a.Key, SourcePath = a.SourcePath }).ToList()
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
