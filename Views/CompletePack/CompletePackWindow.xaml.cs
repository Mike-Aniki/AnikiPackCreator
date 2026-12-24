using AnikiVisualPackCreator.Models;
using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Diagnostics;
using System.ComponentModel;
using System.IO.Compression;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AnikiVisualPackCreator;

public partial class CompletePackWindow : UserControl, INotifyPropertyChanged
{
    private string? currentProjectPath;
    private string? communityPreviewPath;
    private string? currentPackId;
    private PackArchiveInfo? visualPack;
    private PackArchiveInfo? loginPack;
    private PackArchiveInfo? soundPack;
    private PackArchiveInfo? colorPack;
    private bool isDirty;
    private bool suppressDirtyState = true;
    private bool exportStep;
    private readonly Dictionary<PackArchiveKind, CompletePackDraft> drafts = new();
    private readonly HashSet<PackArchiveKind> liveDrafts = new();
    private readonly HashSet<PackArchiveKind> excludedDrafts = new();
    private readonly Dictionary<PackArchiveKind, List<string>> draftErrors = new();
    private readonly Dictionary<PackArchiveKind, List<string>> draftContentErrors = new();
    private bool autoFillDrafts = true;
    internal IEnumerable<string?> ClipboardSourcePaths => drafts.Values
        .SelectMany(draft => draft.Assets.Select(asset => asset.SourcePath).Append(draft.PreviewPath))
        .Append(communityPreviewPath);
    private static readonly PackArchiveKind[] ChildKinds = [PackArchiveKind.Visual, PackArchiveKind.Login, PackArchiveKind.Sound, PackArchiveKind.Color];

    private PackArchiveInfo? GetPack(PackArchiveKind kind) => kind switch
    {
        PackArchiveKind.Visual => visualPack, PackArchiveKind.Login => loginPack,
        PackArchiveKind.Sound => soundPack, PackArchiveKind.Color => colorPack, _ => null
    };
    private bool IsSelected(PackArchiveKind kind) => GetPack(kind) is not null || drafts.ContainsKey(kind);
    private bool IsReady(PackArchiveKind kind) => GetPack(kind) is not null || (drafts.ContainsKey(kind) && draftErrors.TryGetValue(kind, out var errors) && errors.Count == 0);

    internal void RefreshCurrentDrafts(bool refreshUi = true)
    {
        if (OwnerWindow is not PackCreatorWindow shell) return;
        foreach (var kind in ChildKinds)
        {
            if (drafts.TryGetValue(kind, out var existing))
            {
                if (!liveDrafts.Contains(kind)) continue;
                if (!shell.IsCurrentDraft(existing)) { liveDrafts.Remove(kind); continue; }
                var next = shell.CaptureCurrentDraft(kind, true);
                if (next is not null && System.Text.Json.JsonSerializer.Serialize(existing) != System.Text.Json.JsonSerializer.Serialize(next))
                {
                    drafts[kind] = next;
                    MarkDirty();
                }
            }
            else if (refreshUi && autoFillDrafts && GetPack(kind) is null && !excludedDrafts.Contains(kind) && shell.HasCurrentDraft(kind))
            {
                var draft = shell.CaptureCurrentDraft(kind);
                if (draft is not null) { drafts[kind] = draft; liveDrafts.Add(kind); MarkDirty(); }
            }
        }
        if (refreshUi) RefreshUi();
    }

    private void LoadDrafts(CompletePackProjectDocument document)
    {
        drafts.Clear(); liveDrafts.Clear(); excludedDrafts.Clear(); autoFillDrafts = false;
        foreach (var draft in document.Drafts)
        {
            SetPack(draft.Kind, null);
            drafts[draft.Kind] = draft;
        }
    }

    private void UseCurrentDraft(PackArchiveKind kind)
    {
        if (OwnerWindow is not PackCreatorWindow shell || shell.CaptureCurrentDraft(kind) is not { } draft) return;
        SetPack(kind, null);
        drafts[kind] = draft;
        liveDrafts.Add(kind);
        excludedDrafts.Remove(kind);
        MarkDirty();
        RefreshUi();
    }

    private void EditDraftClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !Enum.TryParse<PackArchiveKind>(tag, out var kind)
            || !drafts.TryGetValue(kind, out var draft) || OwnerWindow is not PackCreatorWindow shell) return;
        try
        {
            if (shell.EditCompleteDraft(draft, liveDrafts.Contains(kind))) liveDrafts.Add(kind);
        }
        catch (Exception ex) { ShowError(Loc.Get("ErrorCompleteProjectOpen"), ex); }
    }

    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    private readonly Dictionary<PackArchiveKind, (PackArchiveInfo? Info, BitmapSource? Preview)> previews = new();
    public event PropertyChangedEventHandler? PropertyChanged;

    public CompletePackWindow()
    {
        InitializeComponent();
        DataContext = this;
        VersionTextBox.Text = Loc.Get("DefaultVersion");
        suppressDirtyState = false;
        statusTimer.Tick += (_, _) => { statusTimer.Stop(); StatusTextBlock.Text = string.Empty; };
        Loaded += (_, _) => { RefreshCommunityPreviewUi(); RefreshUi(); UpdateStepStyles(); };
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
        drafts.Clear(); liveDrafts.Clear(); excludedDrafts.Clear(); autoFillDrafts = true;
        visualPack = null;
        loginPack = null;
        soundPack = null;
        colorPack = null;
        suppressDirtyState = false;
        isDirty = false;
        (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".acmp");
        SetStatus(Loc.Get("CompleteStatusNewProject"));
        RefreshCurrentDrafts();
    }

    private void OpenProjectClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Get("DialogOpenCompleteProject"),
            Filter = PackCreatorWindow.ProjectFilter("FilterOpenCompleteProject")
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
            var document = CompletePackProjectService.Load(projectPath);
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

            visualPack = TryLoadSavedPack(document.VisualPackPath, PackArchiveKind.Visual);
            loginPack = TryLoadSavedPack(document.LoginPackPath, PackArchiveKind.Login);
            soundPack = TryLoadSavedPack(document.SoundPackPath, PackArchiveKind.Sound);
            colorPack = TryLoadSavedPack(document.ColorPackPath, PackArchiveKind.Color);
            LoadDrafts(document);

            suppressDirtyState = false;
            isDirty = recovery;
            SetStatus(recovery ? Loc.Get("RecoveryStatus") : Loc.Format("StatusProjectOpened", Path.GetFileName(projectPath)));
            RefreshUi();
        }
        catch (Exception exception)
        {
            suppressDirtyState = false;
            ShowError(Loc.Get("ErrorCompleteProjectOpen"), exception);
        }
    }

    private PackArchiveInfo? TryLoadSavedPack(string? path, PackArchiveKind kind)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return PackArchiveInspectorService.Inspect(path, kind);
        }
        catch
        {
            return null;
        }
    }

    internal void WriteProject(string path)
    {
        CompletePackProjectService.Save(
            path,
            currentPackId ?? string.Empty,
            PackNameTextBox.Text,
            AuthorTextBox.Text,
            VersionTextBox.Text,
            DescriptionTextBox.Text,
            communityPreviewPath,
            visualPack?.SourcePath,
            loginPack?.SourcePath,
            soundPack?.SourcePath,
            colorPack?.SourcePath,
            drafts.Values.ToArray());
    }

    private void SaveProjectClick(object sender, RoutedEventArgs e)
    {
        SaveProject(forceChoosePath: false);
    }

    private void OfferProjectSave(string exportFolder) =>
        ProjectSaveOffer.AfterExport(OwnerWindow, currentProjectPath, isDirty, exportFolder, PackNameTextBox.Text, ".acmp",
            target => SaveProject(forceChoosePath: false, targetPath: target));

    private bool SaveProject(bool forceChoosePath, string? targetPath = null)
    {
        RefreshCurrentDrafts();
        var path = targetPath ?? (forceChoosePath ? null : currentProjectPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            var dialog = new SaveFileDialog
            {
                Title = Loc.Get("DialogSaveCompleteProject"),
                Filter = Loc.Get("FilterSaveCompleteProject"),
                DefaultExt = ".acmp",
                AddExtension = true,
                FileName = MakeSafeFileName(PackNameTextBox.Text) + ".acmp"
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
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".acmp");
            NotifyUi();
            SetStatus(Loc.Format("StatusProjectSaved", Path.GetFileName(path)));
            return true;
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorCompleteProjectSave"), exception);
            return false;
        }
    }

    private void ChooseVisualPackClick(object sender, RoutedEventArgs e) => ChoosePack(PackArchiveKind.Visual);
    private void ChooseLoginPackClick(object sender, RoutedEventArgs e) => ChoosePack(PackArchiveKind.Login);
    private void ChooseSoundPackClick(object sender, RoutedEventArgs e) => ChoosePack(PackArchiveKind.Sound);
    private void ChooseColorPackClick(object sender, RoutedEventArgs e) => ChoosePack(PackArchiveKind.Color);

    private void ClearVisualPackClick(object sender, RoutedEventArgs e) => ClearPack(PackArchiveKind.Visual);
    private void ClearLoginPackClick(object sender, RoutedEventArgs e) => ClearPack(PackArchiveKind.Login);
    private void ClearSoundPackClick(object sender, RoutedEventArgs e) => ClearPack(PackArchiveKind.Sound);
    private void ClearColorPackClick(object sender, RoutedEventArgs e) => ClearPack(PackArchiveKind.Color);

    private void ChoosePack(PackArchiveKind kind)
    {
        var recent = RecentPackExports.GetRecent(kind);
        bool hasDraft = OwnerWindow is PackCreatorWindow shell && shell.HasCurrentDraft(kind);
        if (recent.Count > 0 || hasDraft)
        {
            var picker = CreatorDialog.Create(OwnerWindow, Loc.Get("CompleteSourcePicker"), 560);
            var layout = new StackPanel { Margin = new Thickness(22,0,22,22) };
            var list = new StackPanel();
            string? chosen = null;
            bool browse = false;
            bool useCurrent = false;
            if (hasDraft)
            {
                var current = new Button { Content = Loc.Get("CompleteUseCurrentDraft"), Style = (Style)FindResource("DialogSecondary"), Margin = new Thickness(0,0,0,10) };
                current.Click += (_, _) => { useCurrent = true; picker.DialogResult = true; };
                list.Children.Add(current);
            }
            foreach (var item in recent)
            {
                var button = new Button { Content = $"{item.Name} · v{item.Version} · {FormatBytes(item.FileSizeBytes)}", Style = (Style)FindResource("DialogSecondary"), Margin = new Thickness(0,0,0,6) };
                button.Click += (_, _) => { chosen = item.SourcePath; picker.DialogResult = true; };
                list.Children.Add(button);
            }
            var scroll = new ScrollViewer { Content = list, MaxHeight = 350, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = FindResource("PackListScrollBar");
            layout.Children.Add(scroll);
            var browseButton = new Button { Content = Loc.Get("CompleteBrowseZip"), Style = (Style)FindResource("DialogPrimary"), Margin = new Thickness(0,10,0,0) };
            browseButton.Click += (_, _) => { browse = true; picker.DialogResult = true; };
            layout.Children.Add(browseButton);
            picker.Content = CreatorDialog.Frame(picker, Loc.Get("CompleteSourcePicker"), layout);
            picker.PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) picker.Close(); };
            if (CreatorDialog.ShowModal(picker) != true) return;
            if (useCurrent) { UseCurrentDraft(kind); return; }
            if (!browse && chosen is not null) { ImportPack(kind, chosen); return; }
        }

        var dialog = new OpenFileDialog
        {
            Title = Loc.Format("DialogSelectCompletePack", GetKindDisplayName(kind)),
            Filter = Loc.Get("FilterCompletePackZip"), CheckFileExists = true
        };
        if (dialog.ShowDialog(OwnerWindow) == true) ImportPack(kind, dialog.FileName);
    }

    private void ImportPack(PackArchiveKind kind, string path)
    {
        try
        {
            var info = PackArchiveInspectorService.ValidateForComplete(path, kind);
            drafts.Remove(kind); liveDrafts.Remove(kind); excludedDrafts.Add(kind);
            SetPack(kind, info);
            MarkDirty();
            SetStatus(Loc.Format("CompleteStatusLoaded", info.Name, GetKindDisplayName(kind)));
            RefreshUi();
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorCompletePackSelect"), exception);
        }
    }

    private static string? DroppedZip(IDataObject data) => data.GetDataPresent(DataFormats.FileDrop)
        && data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files
        && File.Exists(files[0]) && string.Equals(Path.GetExtension(files[0]), ".zip", StringComparison.OrdinalIgnoreCase) ? files[0] : null;

    private void PackDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedZip(e.Data) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void PackDrop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag } && Enum.TryParse<PackArchiveKind>(tag, out var kind)
            && DroppedZip(e.Data) is string path) ImportPack(kind, path);
        e.Handled = true;
    }

    private void ClearPack(PackArchiveKind kind)
    {
        drafts.Remove(kind); liveDrafts.Remove(kind); excludedDrafts.Add(kind);
        SetPack(kind, null);
        MarkDirty();
        SetStatus(Loc.Format("CompleteStatusCleared", GetKindDisplayName(kind)));
        RefreshUi();
    }

    private void SetPack(PackArchiveKind kind, PackArchiveInfo? info)
    {
        switch (kind)
        {
            case PackArchiveKind.Visual:
                visualPack = info;
                break;
            case PackArchiveKind.Login:
                loginPack = info;
                break;
            case PackArchiveKind.Sound:
                soundPack = info;
                break;
            case PackArchiveKind.Color:
                colorPack = info;
                break;
        }
    }

    private bool ValidateExport()
    {
        RefreshCurrentDrafts();
        NormalizeMetadataFields();
        EnsurePackId();
        return ValidateCommunity(PackValidationOperation.Export) && ValidateProject();
    }

    private async void ImportIntoPlayniteClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateExport()) return;
        await PlaynitePackImport.ImportAsync(OwnerWindow, PackArchiveKind.Complete, path => GenerateZip(path, separate: false), SetStatus);
    }

    private async void TestInThemeClick(object sender, RoutedEventArgs e)
    {
        RefreshCurrentDrafts();
        if (!ThemeTestReady) return;
        var archives = ChildKinds.Select(GetPack).OfType<PackArchiveInfo>().ToArray();
        var snapshot = drafts.Values.ToArray();
        await PlayniteLoginPreview.TestPackAsync(OwnerWindow, PackArchiveKind.Complete,
            directory => ProcessingWindow.Run(OwnerWindow, Loc.Get("PackThemeTestStarting"),
                report => CompletePackThemePreview.Prepare(directory, archives, snapshot, report), allowCancel: true),
            SetStatus);
    }

    private void ExportZipClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateExport()) return;

        var dialog = new SaveFileDialog
        {
            Title = Loc.Get("DialogExportCompletePack"),
            Filter = Loc.Get("FilterCompletePackZip"),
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
            var destinationPath = dialog.FileName;
            GenerateZip(destinationPath, ExportIndividualPacks.IsChecked == true);

            SetStatus(Loc.Format("CompleteStatusPackExported", Path.GetFileName(dialog.FileName)));
            OfferProjectSave(Path.GetDirectoryName(dialog.FileName)!);
            ProcessingWindow.ShowExportCompleted(OwnerWindow, dialog.FileName);
        }
        catch (OperationCanceledException)
        {
            SetStatus(Loc.Get("ProcessingCancelled"));
        }
        catch (Exception exception)
        {
            ShowError(Loc.Get("ErrorCompletePackExport"), exception);
        }
    }


    private void GenerateZip(string destination, bool separate)
    {
        var packId = currentPackId!;
        var name = PackNameTextBox.Text;
        var author = AuthorTextBox.Text;
        var version = VersionTextBox.Text;
        var description = DescriptionTextBox.Text;
        var preview = communityPreviewPath;
        var snapshot = drafts.Values.ToArray();
        var archives = ChildKinds.Select(GetPack).OfType<PackArchiveInfo>().ToArray();
        ProcessingWindow.Run(OwnerWindow, Loc.Get("CompleteStatusGeneratingPack"), report =>
            CompletePackDraftExportService.Export(destination, packId, name, author, version, description, preview,
                archives, snapshot, separate, report), allowCancel: true);
    }

    private void ShareCommunityPackClick(object sender, RoutedEventArgs e)
    {
        const string submissionUrl = "https://github.com/Mike-Aniki/AnikiCommunityPacks/issues/new?template=complete-pack-submission.yml";

        RefreshCurrentDrafts();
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
            var snapshot = drafts.Values.ToArray();
            var archives = ChildKinds.Select(GetPack).OfType<PackArchiveInfo>().ToArray();
            CommunitySubmissionService.PrepareAndOpen(
                OwnerWindow,
                new CommunitySubmissionContext
                {
                    PackId = currentPackId!,
                    Kind = PackArchiveKind.Complete,
                    PackName = PackNameTextBox.Text,
                    Author = AuthorTextBox.Text,
                    Version = VersionTextBox.Text,
                    IncludedKinds = GetIncludedKinds()
                },
                submissionUrl,
                destination => ProcessingWindow.Run(OwnerWindow, Loc.Get("CompleteStatusGeneratingPack"), report =>
                    CompletePackDraftExportService.Export(destination, packId, name, author, version, description, preview,
                        archives, snapshot, false, report), allowCancel: true),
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
            errors.Add(Loc.Get("CompleteValidationEnterPackName"));
        }

        if (string.IsNullOrWhiteSpace(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("CompleteValidationEnterVersion"));
        }
        else if (!IsValidPackVersion(VersionTextBox.Text))
        {
            errors.Add(Loc.Get("ValidationInvalidVersion"));
        }

        if (!IsSelected(PackArchiveKind.Visual))
        {
            errors.Add(Loc.Get("CompleteValidationVisualRequired"));
        }

        if (!IsSelected(PackArchiveKind.Login))
        {
            errors.Add(Loc.Get("CompleteValidationLoginRequired"));
        }

        foreach (var pack in new[] { visualPack, loginPack, soundPack, colorPack }.Where(item => item is not null))
        {
            try
            {
                PackArchiveInspectorService.Inspect(pack!.SourcePath, pack.Kind);
            }
            catch (Exception exception)
            {
                errors.Add($"{GetKindDisplayName(pack!.Kind)}: {exception.Message}");
            }
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(currentPackId)) ids.Add(currentPackId.Trim());
        foreach (var pack in new[] { visualPack, loginPack, soundPack, colorPack }.Where(item => item is not null))
        {
            if (!ids.Add(pack!.Id.Trim()))
                errors.Add(Loc.Format("CompleteValidationDuplicateChildId", pack.Id));
            try { PackArchiveInspectorService.ValidateForComplete(pack.SourcePath, pack.Kind); }
            catch (Exception exception) { errors.Add($"{GetKindDisplayName(pack.Kind)}: {exception.Message}"); }
        }

        foreach (var draft in drafts.Values)
        {
            errors.AddRange(draft.Errors().Select(error => $"{GetKindDisplayName(draft.Kind)}: {error}"));
            if (!ids.Add(draft.Id.Trim())) errors.Add(Loc.Format("CompleteValidationDuplicateChildId", draft.Id));
        }
        if (errors.Count == 0)
        {
            SetStatus(Loc.Get("CompleteStatusProjectValid"));
            return true;
        }

        SetStatus(Loc.Get("StatusValidationFailed"));
        CreatorDialog.Show(
            OwnerWindow,
            string.Join("\n\n", errors),
            Loc.Get("CompleteValidationIncompleteTitle"),
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        return false;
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


    private void RefreshUi()
    {
        draftErrors.Clear();
        draftContentErrors.Clear();
        foreach (var draft in drafts.Values)
        {
            var contentErrors = draft.ContentErrors();
            draftContentErrors[draft.Kind] = contentErrors;
            var metadataErrors = PackValidationService.ValidateCommon(draft.Kind, draft.Id,
                draft.Name, draft.Author, draft.Version, draft.Description, draft.PreviewPath,
                PackValidationOperation.Export).Errors;
            draftErrors[draft.Kind] = contentErrors.Concat(metadataErrors).Distinct().ToList();
        }
        RefreshSlot(PackArchiveKind.Visual, visualPack, true);
        RefreshSlot(PackArchiveKind.Login, loginPack, true);
        RefreshSlot(PackArchiveKind.Sound, soundPack, false);
        RefreshSlot(PackArchiveKind.Color, colorPack, false);
        int required = (IsReady(PackArchiveKind.Visual) ? 1 : 0) + (IsReady(PackArchiveKind.Login) ? 1 : 0);
        int optional = (IsSelected(PackArchiveKind.Sound) ? 1 : 0) + (IsSelected(PackArchiveKind.Color) ? 1 : 0);
        RequiredProgressText.Text = Loc.Format("CompleteRequiredProgress", required);
        RequiredProgressText.SetResourceReference(TextBlock.ForegroundProperty, required == 2 ? "SuccessTextBrush" : "AccentBrush");
        OptionalProgressText.Text = Loc.Format("CompleteOptionalProgress", optional);
        RequiredProgressFirst.Visibility = required >= 1 ? Visibility.Visible : Visibility.Collapsed;
        RequiredProgressSecond.Visibility = required == 2 ? Visibility.Visible : Visibility.Collapsed;
        var progressBrush = required == 2 ? "SuccessTextBrush" : "AccentBrush";
        RequiredProgressFirst.SetResourceReference(Border.BackgroundProperty, progressBrush);
        RequiredProgressSecond.SetResourceReference(Border.BackgroundProperty, progressBrush);
        RefreshExportBlock();
        if (!ContentReady && exportStep) ShowStep(false);
        NotifyUi();
    }

    private void RefreshSlot(PackArchiveKind kind, PackArchiveInfo? info, bool required)
    {
        string name = kind.ToString();
        var edit = (Button)FindName(name + "DraftEditButton");
        var choose = (Button)FindName(name + "ChooseButton");
        var card = (Border)FindName(name + "PackCard");
        var frame = (Border)FindName(name + "PreviewFrame");
        var issues = (Border)FindName(name + "IssuesPanel");
        var actions = (Grid)FindName(name + "Actions");
        edit.Visibility = Visibility.Collapsed;
        edit.SetResourceReference(StyleProperty, "VisualAction");
        choose.SetResourceReference(StyleProperty, "VisualAction");
        actions.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        actions.ColumnDefinitions[1].Width = GridLength.Auto;
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        issues.Visibility = Visibility.Collapsed;
        frame.Visibility = Visibility.Visible;

        if (drafts.TryGetValue(kind, out var draft))
        {
            var errors = draftErrors[kind];
            var contentErrors = draftContentErrors[kind];
            bool ready = errors.Count == 0;
            bool contentReady = contentErrors.Count == 0;
            var draftPreview = ReadDraftPreview(draft.PreviewPath);
            ((System.Windows.Controls.Image)FindName(name + "Preview")).Source = draftPreview;
            ((StackPanel)FindName(name + "Empty")).Visibility = draftPreview is null ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)FindName(name + "DropText")).Text = Loc.Get("CompletePreviewUnavailable");
            var display = string.IsNullOrWhiteSpace(draft.Name) ? Loc.Get("VisualUntitledProject") : draft.Name;
            ((TextBlock)FindName(name + "NameText")).Text = display;
            var label = Loc.Get(liveDrafts.Contains(kind) ? "CompleteLiveDraft" : "CompleteSavedDraft");
            ((TextBlock)FindName(name + "MetaText")).Text = label + " · " + Loc.Get(ready ? "CompleteDraftReady" : "CompleteDraftIncomplete");
            var stateText = (TextBlock)FindName(name + "StateText");
            stateText.Text = ready ? "✓ " + Loc.Get("CompleteDraftReady") : "! " + Loc.Get("CompleteDraftIncomplete");
            stateText.SetResourceReference(TextBlock.ForegroundProperty, ready ? "SuccessTextBrush" : "AccentBrush");
            choose.Content = Loc.Get("CompleteReplacePack");
            ((Button)FindName(name + "ClearButton")).Visibility = Visibility.Visible;
            edit.Content = Loc.Get(ready ? "CompleteEditDraft" : contentReady ? "CompleteFinalizePackAction" : "CompleteFixContentAction");
            edit.Visibility = Visibility.Visible;
            if (!ready)
            {
                card.SetResourceReference(Border.BorderBrushProperty, "WarningBorderBrush");
                frame.Visibility = draftPreview is null ? Visibility.Collapsed : Visibility.Visible;
                issues.Visibility = Visibility.Visible;
                var status = (TextBlock)FindName(name + "IssuesStatus");
                status.Text = Loc.Get(contentReady ? "CompleteChildContentReady" : "CompleteChildContentIncomplete");
                status.SetResourceReference(TextBlock.ForegroundProperty, contentReady ? "SuccessTextBrush" : "AccentBrush");
                ((TextBlock)FindName(name + "IssuesTitle")).Text = Loc.Format("CompleteIssuesCount", errors.Count);
                ((TextBlock)FindName(name + "IssuesText")).Text = string.Join("\n", errors.Select(error => "• " + error));
                ((TextBlock)FindName(name + "IssuesHint")).Text = Loc.Get(required ? "CompleteRequiredIssueHint" : "CompleteOptionalIssueHint");
                choose.SetResourceReference(StyleProperty, "VisualQuietAction");
                edit.SetResourceReference(StyleProperty, "VisualPrimary");
                actions.ColumnDefinitions[0].Width = GridLength.Auto;
                actions.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            }
            var summaryText = (TextBlock)FindName(name + "SummaryText");
            summaryText.Text = $"{(ready ? "✓" : "!")}  {GetKindDisplayName(kind)}\n" +
                (ready ? Loc.Get("CompleteDraftReady") : Loc.Format("CompleteIssuesCount", errors.Count));
            summaryText.SetResourceReference(TextBlock.ForegroundProperty, ready ? "SuccessTextBrush" : "AccentBrush");
            return;
        }
        if (!previews.TryGetValue(kind, out var cached) || !ReferenceEquals(cached.Info, info))
        {
            cached = (info, ReadPackPreview(info));
            previews[kind] = cached;
        }
        ((System.Windows.Controls.Image)FindName(name + "Preview")).Source = cached.Preview;
        ((StackPanel)FindName(name + "Empty")).Visibility = cached.Preview is null ? Visibility.Visible : Visibility.Collapsed;
        ((TextBlock)FindName(name + "DropText")).Text = Loc.Get(info is null ? "CompleteDropZip" : "CompletePreviewUnavailable");
        var state = (TextBlock)FindName(name + "StateText");
        state.Text = info is not null ? "✓ " + Loc.Get("CompleteDraftReady")
            : required ? "! " + Loc.Get("CompleteSummaryMissingRequired") : "—";
        if (info is null && required)
        {
            card.SetResourceReference(Border.BorderBrushProperty, "WarningBorderBrush");
            choose.SetResourceReference(StyleProperty, "VisualPrimary");
        }
        var stateBrush = info is not null ? "SuccessTextBrush" : required ? "AccentBrush" : "MutedTextBrush";
        state.SetResourceReference(TextBlock.ForegroundProperty, stateBrush);
        var title = (TextBlock)FindName(name + "NameText");
        var emptyTitle = Loc.Get(required ? "CompleteNoPackSelected" : "CompleteSummaryOptionalNotIncluded");
        title.Text = info?.Name ?? (emptyTitle.Length == 0 ? emptyTitle : char.ToUpperInvariant(emptyTitle[0]) + emptyTitle.Substring(1));
        var meta = (TextBlock)FindName(name + "MetaText");
        meta.Text = info is null ? Loc.Get("Complete" + name + "Hint") : $"{(string.IsNullOrWhiteSpace(info.Author) ? Loc.Get("CompleteUnknownAuthor") : info.Author)}  ·  v{info.Version}  ·  {FormatBytes(info.FileSizeBytes)}";
        ((Button)FindName(name + "ChooseButton")).Content = Loc.Get(info is null ? "CompleteAddPack" : "CompleteReplacePack");
        ((Button)FindName(name + "ClearButton")).Visibility = info is null ? Visibility.Collapsed : Visibility.Visible;
        var summary = (TextBlock)FindName(name + "SummaryText");
        summary.Text = $"{(info is not null ? "✓" : required ? "!" : "—")}  {GetKindDisplayName(kind)}\n" +
            Loc.Get(info is not null ? "CompleteDraftReady" : required ? "CompleteSummaryMissingRequired" : "CompleteSummaryOptionalNotIncluded");
        summary.SetResourceReference(TextBlock.ForegroundProperty, stateBrush);
    }

    private IEnumerable<PackArchiveKind> BlockingKinds() => ChildKinds.Where(kind =>
        !IsReady(kind) && (kind is PackArchiveKind.Visual or PackArchiveKind.Login || IsSelected(kind)));

    private void RefreshExportBlock()
    {
        var blockers = BlockingKinds().ToArray();
        bool blocked = blockers.Length > 0;
        ExportBlockedPanel.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
        ResolveBlockButton.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
        ContinueExportButton.SetResourceReference(StyleProperty, blocked ? "VisualAction" : "VisualPrimary");
        if (!blocked) return;

        ExportBlockedReason.Text = string.Join("\n", blockers.Select(kind =>
            "• " + GetKindDisplayName(kind) + " — " + (draftErrors.TryGetValue(kind, out var errors)
                ? Loc.Format("CompleteIssuesCount", errors.Count) : Loc.Get("CompleteSummaryMissingRequired"))));
        bool optionalOnly = blockers.All(kind => kind is PackArchiveKind.Sound or PackArchiveKind.Color);
        ExportBlockedHint.Text = Loc.Get(optionalOnly ? "CompleteOptionalIssueHint" : "CompleteRequiredIssueHint");
        var first = blockers[0];
        var action = !drafts.ContainsKey(first) ? "CompleteAddSpecificPack" :
            draftContentErrors[first].Count > 0 ? "CompleteFixSpecificPack" : "CompleteFinalizeSpecificPack";
        ResolveBlockButton.Content = Loc.Format(action, GetKindDisplayName(first));
    }

    private void ResolveBlockClick(object sender, RoutedEventArgs e)
    {
        var blockers = BlockingKinds().ToArray();
        if (blockers.Length == 0) return;
        var kind = blockers[0];
        if (drafts.ContainsKey(kind))
            EditDraftClick((Button)FindName(kind + "DraftEditButton"), e);
        else
            ChoosePack(kind);
    }

    private static BitmapSource? ReadPackPreview(PackArchiveInfo? info)
    {
        if (info is null) return null;
        try
        {
            using var archive = ZipFile.OpenRead(info.SourcePath);
            var entry = archive.Entries.FirstOrDefault(e => string.Equals(e.FullName, "preview.jpg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(e.FullName, "preview.png", StringComparison.OrdinalIgnoreCase));
            if (entry is null || entry.Length <= 0 || entry.Length > CommunityPreviewService.MaximumPreviewBytes) return null;
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            buffer.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 640;
            bitmap.StreamSource = buffer;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch { return null; }
    }

    private static BitmapSource? ReadDraftPreview(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 640; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze(); return bitmap;
        }
        catch { return null; }
    }

    public bool ContentReady => IsReady(PackArchiveKind.Visual) && IsReady(PackArchiveKind.Login)
        && drafts.Keys.All(IsReady);

    public bool ThemeTestReady => IsSelected(PackArchiveKind.Visual) && IsSelected(PackArchiveKind.Login)
        && drafts.Keys.All(kind => draftContentErrors.TryGetValue(kind, out var errors) && errors.Count == 0);
    public string ProjectDisplayName => (string.IsNullOrWhiteSpace(currentProjectPath)
        ? Loc.Get("VisualUntitledProject") : Path.GetFileNameWithoutExtension(currentProjectPath)) + (isDirty ? " *" : "");
    public string TotalSizeText => drafts.Count > 0 ? Loc.Get("CompleteDraftSizePending") : Loc.Format("CompleteTotalSize", FormatBytes(new[] { visualPack, loginPack, soundPack, colorPack }.Sum(p => p?.FileSizeBytes ?? 0L)));
    public string ContentReadyText => Loc.Get(ContentReady ? "LoginContentReady" : drafts.Keys.Any(k => !IsReady(k)) ? "CompleteDraftsNeedDetails" : !IsSelected(PackArchiveKind.Visual) && !IsSelected(PackArchiveKind.Login) ? "CompleteStatusSelect" : !IsSelected(PackArchiveKind.Visual) ? "CompleteValidationVisualRequired" : "CompleteValidationLoginRequired");
    private void GoToPack(PackArchiveKind kind)
    {
        ShowStep(false);
        var actionName = drafts.ContainsKey(kind) ? "DraftEditButton" : "ChooseButton";
        PackChecklistEntry.FocusField(FindName(kind + actionName) as FrameworkElement);
    }

    public IEnumerable<PackChecklistEntry> ExportChecklist
    {
        get
        {
            yield return new(Loc.Get("CompleteVisualPack"), IsReady(PackArchiveKind.Visual), Loc.Get("CompleteValidationVisualRequired"),
                () => GoToPack(PackArchiveKind.Visual));
            yield return new(Loc.Get("CompleteLoginPack"), IsReady(PackArchiveKind.Login), Loc.Get("CompleteValidationLoginRequired"),
                () => GoToPack(PackArchiveKind.Login));
            foreach (var kind in drafts.Keys.Where(k => !IsReady(k)))
                yield return new(GetKindDisplayName(kind), false, Loc.Get("CompleteDraftsNeedDetails"),
                    () => GoToPack(kind));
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
        foreach (var name in new[] { nameof(ContentReady), nameof(ThemeTestReady), nameof(ProjectDisplayName), nameof(ContentReadyText), nameof(TotalSizeText), nameof(ExportChecklist), nameof(ExportMissingDetails), nameof(ExportDetailsReady) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private void UpdateStepStyles()
    {
        ContentStep.SetResourceReference(StyleProperty, exportStep ? "VisualStepComplete" : "VisualStepActive");
        ExportStep.SetResourceReference(StyleProperty, exportStep ? "VisualStepActive" : "VisualStep");
    }

    private void ShowStep(bool export)
    {
        var next = export && ContentReady;
        if (exportStep != next) WorkspaceScroll.ScrollToTop();
        exportStep = next;
        ContentWorkspace.Visibility = exportStep ? Visibility.Collapsed : Visibility.Visible;
        ExportWorkspace.Visibility = exportStep ? Visibility.Visible : Visibility.Collapsed;
        UpdateStepStyles();
        NotifyUi();
    }

    private void ChangeStep(object sender, RoutedEventArgs e) => ShowStep(sender is FrameworkElement { Tag: "Export" });

    private string GetKindDisplayName(PackArchiveKind kind)
    {
        return kind switch
        {
            PackArchiveKind.Visual => Loc.Get("CompleteVisualPack"),
            PackArchiveKind.Login => Loc.Get("CompleteLoginPack"),
            PackArchiveKind.Sound => Loc.Get("CompleteSoundPack"),
            PackArchiveKind.Color => Loc.Get("CompleteColorPack"),
            _ => kind.ToString()
        };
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
            slug = "custom-complete-pack";
        }

        return $"{slug}-{Guid.NewGuid().ToString("N")[..8]}";
    }

    private static bool IsValidPackVersion(string version)
    {
        return Regex.IsMatch(
            version.Trim(),
            @"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$");
    }

    private static string MakeSafeFileName(string value)
    {
        var result = string.IsNullOrWhiteSpace(value) ? "CompletePack" : value.Trim();
        foreach (var character in Path.GetInvalidFileNameChars())
        {
            result = result.Replace(character, '_');
        }

        return string.IsNullOrWhiteSpace(result) ? "CompletePack" : result;
    }

    private void WorkspaceSizeChanged(object sender, System.Windows.SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 980 || e.NewSize.Height < 620;
        var singleCardColumn = e.NewSize.Width < 700;
        var compactHeader = e.NewSize.Width < 760;
        WorkspaceScroll.VerticalScrollBarVisibility = compact ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;

        PlaceWorkspaceSidebar(ContentWorkspace, ContentSidebar, 300, compact);
        PlaceWorkspaceSidebar(ExportWorkspace, ExportSidebar, 340, compact);
        PlaceInPair(LoginPackCard, singleCardColumn);
        PlaceInPair(ColorPackCard, singleCardColumn);
        PlaceInPair(ExportPreviewPanel, singleCardColumn);

        Grid.SetRow(ProjectSteps, compactHeader ? 1 : 0);
        Grid.SetColumn(ProjectSteps, compactHeader ? 0 : 1);
        Grid.SetColumnSpan(ProjectSteps, compactHeader ? 3 : 1);
        ProjectSteps.Margin = compactHeader ? new Thickness(0, 6, 0, 0) : new Thickness(0);
        ProjectNameLabel.Visibility = compactHeader ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void PlaceWorkspaceSidebar(Grid workspace, Border sidebar, int wideWidth, bool below)
    {
        workspace.ColumnDefinitions[1].Width = new GridLength(below ? 0 : 12);
        workspace.ColumnDefinitions[2].Width = new GridLength(below ? 0 : wideWidth);
        PlaceInPair(sidebar, below);
    }

    private static void PlaceInPair(FrameworkElement element, bool below)
    {
        Grid.SetRow(element, below ? 1 : 0);
        Grid.SetColumn(element, below ? 0 : 2);
        element.Margin = below ? new Thickness(0, 10, 0, 0) : new Thickness(0);
    }

    private void WorkspacePreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (WorkspaceScroll.ScrollableHeight <= 0) return;
        WorkspaceScroll.ScrollToVerticalOffset(WorkspaceScroll.VerticalOffset - e.Delta);
        e.Handled = true;
    }

    private void PackCardsSizeChanged(object sender, System.Windows.SizeChangedEventArgs e)
    {
        if (VisualPreviewFrame is null || LoginPreviewFrame is null ||
            SoundPreviewFrame is null || ColorPreviewFrame is null || e.NewSize.Height <= 0)
        {
            return;
        }

        var height = WorkspaceScroll.VerticalScrollBarVisibility == ScrollBarVisibility.Auto
            ? 110 : Math.Clamp(Math.Floor((e.NewSize.Height - 390) / 2), 76, 140);
        VisualPreviewFrame.Height = height;
        LoginPreviewFrame.Height = height;
        SoundPreviewFrame.Height = height;
        ColorPreviewFrame.Height = height;
    }

    private static string FormatBytes(long bytes)
    {
        var french = Loc.ActiveLanguage == "fr";
        if (bytes < 1024L * 1024L)
        {
            return $"{bytes / 1024d:0.0} {(french ? "Ko" : "KB")}";
        }

        return $"{bytes / (1024d * 1024d):0.0} {(french ? "Mo" : "MB")}";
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
            (OwnerWindow as PackCreatorWindow)?.ScheduleRecoveryDraft(".acmp", WriteProject);
            (OwnerWindow as PackCreatorWindow)?.QueueClipboardCleanup();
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

    public bool HasUnsavedChanges => isDirty;

    public bool ConfirmClose() => ConfirmDiscardChanges();
    public void Deactivate() { }
    public void OnHostClosed() { statusTimer.Stop(); }

    private Window OwnerWindow => Window.GetWindow(this)
        ?? Application.Current.MainWindow
        ?? throw new InvalidOperationException(Loc.Get("CreatorHostMissing"));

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

        previewImage.Source = CommunityPreviewService.LoadPreviewBitmap(communityPreviewPath, 640);
        previewFileText.Text = string.IsNullOrWhiteSpace(communityPreviewPath)
            ? Loc.Get("CommunityPreviewNone")
            : Path.GetFileName(communityPreviewPath);

        clearPreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(communityPreviewPath);
        RefreshPackIdUi();
        NotifyUi();
    }

    private void RefreshPackIdUi()
    {
        if (FindName("PackIdValueTextBlock") is TextBlock packIdValueTextBlock)
        {
            packIdValueTextBlock.Text = string.IsNullOrWhiteSpace(currentPackId)
                ? Loc.Get("PackIdPending")
                : currentPackId;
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
            Title = Loc.Get("DialogRestoreCompleteZip"),
            Filter = Loc.Get("FilterCompletePackZip"),
            CheckFileExists = true
        };

        if (dialog.ShowDialog(OwnerWindow) != true)
        {
            return;
        }

        var shell = OwnerWindow as PackCreatorWindow;
        if (shell is not null && !shell.ConfirmRestoredChildProjectsCanReplaceCurrent())
        {
            return;
        }

        try
        {
            var restorePath = dialog.FileName;
            var restored = PackRestorePrompt.Run(OwnerWindow, restorePath, PackArchiveKind.Complete);
            if (restored is null) return;
            var document = CompletePackProjectService.Load(restored.ProjectPath);
            ShowStep(false);

            suppressDirtyState = true;
            currentProjectPath = restored.ProjectPath;
            shell?.RememberProject(restored.ProjectPath);
            currentPackId = document.PackId;
            PackNameTextBox.Text = document.PackName ?? string.Empty;
            AuthorTextBox.Text = document.Author ?? string.Empty;
            VersionTextBox.Text = string.IsNullOrWhiteSpace(document.Version) ? Loc.Get("DefaultVersion") : document.Version;
            DescriptionTextBox.Text = document.Description ?? string.Empty;
            communityPreviewPath = document.CommunityPreviewPath;

            visualPack = TryLoadSavedPack(document.VisualPackPath, PackArchiveKind.Visual);
            loginPack = TryLoadSavedPack(document.LoginPackPath, PackArchiveKind.Login);
            soundPack = TryLoadSavedPack(document.SoundPackPath, PackArchiveKind.Sound);
            colorPack = TryLoadSavedPack(document.ColorPackPath, PackArchiveKind.Color);
            LoadDrafts(document);

            isDirty = false;
            (OwnerWindow as PackCreatorWindow)?.ClearRecoveryDraft(".acmp");
            RefreshCommunityPreviewUi();
            RefreshPackIdUi();
            SetStatus(Loc.Format(restored.Reused ? "StatusProjectOpened" : "StatusProjectRestored", Path.GetFileName(restored.ProjectPath)));
            RefreshUi();

            shell?.LoadRestoredChildProjects(restored.ChildProjectPaths);

            if (!restored.Reused) CreatorDialog.Show(
                OwnerWindow,
                Loc.Format("RestoreCompleteSuccessMessage", restored.ChildProjectPaths.Count, restored.RestoreDirectory),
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

    private bool ValidateCommunity(PackValidationOperation operation)
    {
        var result = PackValidationService.ValidateCommon(PackArchiveKind.Complete,
            currentPackId, PackNameTextBox.Text, AuthorTextBox.Text,
            VersionTextBox.Text, DescriptionTextBox.Text, communityPreviewPath, operation);
        if (result.IsValid) return true;
        CreatorDialog.Show(OwnerWindow, PackValidationService.FormatErrors(result),
            Loc.Get(operation == PackValidationOperation.Publish
                ? "ValidationPublishBlockedTitle" : "ValidationExportBlockedTitle"),
            MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private IReadOnlyList<PackArchiveKind> GetIncludedKinds()
    {
        var kinds = new List<PackArchiveKind> { PackArchiveKind.Visual, PackArchiveKind.Login };
        if (IsSelected(PackArchiveKind.Sound))
        {
            kinds.Add(PackArchiveKind.Sound);
        }

        if (IsSelected(PackArchiveKind.Color))
        {
            kinds.Add(PackArchiveKind.Color);
        }

        return kinds;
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

}
