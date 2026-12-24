using AnikiVisualPackCreator.Models;
using AnikiVisualPackCreator.Infrastructure;
using AnikiVisualPackCreator.Services;
using System;
using System.Collections.Generic;
using System.IO;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Velopack;
using Screen = System.Windows.Forms.Screen;

namespace AnikiVisualPackCreator;

public partial class PackCreatorWindow : Window
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const double StartupWorkAreaMargin = 12.0;

    private bool isInitialized;
    private readonly DispatcherTimer recoveryTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ProjectRecoverySchedule recoverySchedule = new();
    private ProjectRecoverySession? recoverySession;
    private bool clipboardCleanupQueued;
    private bool isFullscreen;
    private WindowState windowStateBeforeFullscreen;
    private bool openingCompleteProject;
    private LoginPackWindow? loginPackView;
    private CompletePackWindow? completePackView;
    private AboutWindow? aboutView;
    private System.Windows.Controls.RadioButton? completeGuidanceTab;
    private readonly List<Action> completeGuidanceCleanup = new();
    private readonly InstalledAppUpdate installedAppUpdate = new();
    private readonly CancellationTokenSource updateCancellation = new();
    private Task<bool>? updateCheck;
    private VelopackAsset? downloadedUpdate;
    private string? portableUpdateUrl;
    private bool restartForUpdate;
    private bool updateBannerDismissed;

    public PackCreatorWindow()
    {
        InitializeComponent();
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(CompleteGuidanceTabChecked));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11 || (e.Key == Key.Escape && isFullscreen))
            {
                if (!e.IsRepeat)
                {
                    if (isFullscreen) ExitFullscreen();
                    else EnterFullscreen();
                }

                e.Handled = true;
                return;
            }

            if (VisualPackView.IsVisible && VisualPackView.HandleProjectShortcut(e)) e.Handled = true;
        };
        SourceInitialized += WindowSourceInitialized;
        Loaded += (_, _) =>
        {
            if (!TryRestoreWindowPlacement()) EnsureWindowFitsCurrentWorkArea();
            if (CreatorPreferences.Current.StartMaximized) WindowState = WindowState.Maximized;
            UpdateWindowCorners();
            UpdateMaximizeButton();
            isInitialized = true;
            HomeTab.IsChecked = true;
            ShowHome();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(InitializeRecovery));
            if (CreatorPreferences.Current.CheckUpdatesOnStartup) _ = CheckUpdatesOnStartupAsync();
        };
    }

    private async Task CheckUpdatesOnStartupAsync()
    {
        try { await CheckForUpdatesAsync(); }
        catch (Exception exception) { System.Diagnostics.Debug.WriteLine(exception); }
    }

    internal Task<bool> CheckForUpdatesAsync(bool userInitiated = false)
    {
        if (userInitiated)
        {
            updateBannerDismissed = false;
            if (!string.IsNullOrEmpty(UpdateBannerText.Text)) UpdateBanner.Visibility = Visibility.Visible;
        }
        if (updateCheck is { IsCompleted: false }) return updateCheck;
        return updateCheck = RunUpdateCheckAsync();
    }

    private async Task<bool> RunUpdateCheckAsync()
    {
        if (!installedAppUpdate.IsInstalled)
        {
            var result = await AppUpdateService.CheckAsync(updateCancellation.Token);
            if (!result.IsUpdateAvailable || !isInitialized) return false;
            portableUpdateUrl = result.PortableDownloadUrl ?? result.ReleaseUrl;
            ShowUpdateBanner(Loc.Format("HomeUpdateAvailable", result.LatestVersion),
                result.PortableDownloadUrl is null ? "UpdateOpenRelease" : "UpdateDownloadPortable");
            return true;
        }

        downloadedUpdate = installedAppUpdate.Pending;
        if (downloadedUpdate is null)
        {
            var update = await installedAppUpdate.CheckAsync();
            if (update is null || !isInitialized) return false;
            var version = update.TargetFullRelease.Version.ToString();
            ShowUpdateBanner(Loc.Format("UpdateDownloading", version));
            try
            {
                await installedAppUpdate.DownloadAsync(update, updateCancellation.Token);
                downloadedUpdate = installedAppUpdate.Pending
                    ?? throw new InvalidOperationException("The update package was not staged.");
            }
            catch
            {
                if (isInitialized) ShowUpdateBanner(Loc.Format("UpdateDownloadFailed", version), "UpdateRetry");
                throw;
            }
        }

        if (isInitialized) ShowUpdateBanner(Loc.Format("UpdateReady", downloadedUpdate.Version.ToString()), "UpdateRestart");
        return true;
    }

    private void ShowUpdateBanner(string message, string? action = null)
    {
        UpdateBannerText.Text = message;
        UpdateActionButton.Content = action is null ? null : Loc.Get(action);
        UpdateActionButton.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        if (!updateBannerDismissed) UpdateBanner.Visibility = Visibility.Visible;
    }

    private void UpdateLaterClick(object sender, RoutedEventArgs e)
    {
        updateBannerDismissed = true;
        UpdateBanner.Visibility = Visibility.Collapsed;
    }

    private async void UpdateActionClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (downloadedUpdate is not null)
            {
                restartForUpdate = true;
                try { Close(); }
                finally { restartForUpdate = false; }
            }
            else if (portableUpdateUrl is not null)
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(portableUpdateUrl) { UseShellExecute = true });
            }
            else
            {
                await CheckForUpdatesAsync();
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            if (isInitialized) CreatorDialog.Show(this, Loc.Get("HomeUpdateCheckFailed"), Loc.Get("UpdateTitle"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void InitializeRecovery()
    {
        try
        {
            recoverySession = ProjectRecoverySession.OpenAbandoned();
            if (recoverySession is not null)
            {
                var drafts = recoverySession.GetDrafts();
                var result = CreatorDialog.Show(this, Loc.Format("RecoveryPrompt", drafts.Length),
                    Loc.Get("RecoveryTitle"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    foreach (var draft in drafts)
                        OpenProjectFile(draft, recovery: true);
                }
                else
                {
                    if (result == MessageBoxResult.No) recoverySession.Finish();
                    else recoverySession.Release();
                    recoverySession = null;
                }
            }

            recoverySession ??= ProjectRecoverySession.Start();
            recoveryTimer.Tick += (_, _) => SaveRecoveryDrafts();
            if (recoverySchedule.HasPendingDrafts) recoveryTimer.Start();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(exception.Message);
        }
    }

    private void SaveRecoveryDrafts()
    {
        if (recoverySession is null) return;

        completePackView?.RefreshCurrentDrafts(refreshUi: false);
        var clipboardDraftSaved = false;
        recoverySchedule.SaveDue(Environment.TickCount64, (extension, write) =>
        {
            var saved = recoverySession.Save(extension, write);
            if (saved && ProjectRecoverySession.SupportsClipboardImages(extension)) clipboardDraftSaved = true;
            return saved;
        });
        if (clipboardDraftSaved)
        {
            var sources = GetClipboardSourcePaths().ToArray();
            VisualPackView.PruneClipboardImages(sources);
            recoverySession.PruneClipboardImages(sources);
        }
        if (!recoverySchedule.HasPendingDrafts) recoveryTimer.Stop();
    }

    internal void ScheduleRecoveryDraft(string extension, Action<string> writeProject)
    {
        recoverySchedule.MarkChanged(extension, writeProject, Environment.TickCount64);
        if (recoverySession is not null) recoveryTimer.Start();
    }

    internal void ClearRecoveryDraft(string extension)
    {
        recoverySchedule.Clear(extension);
        recoverySession?.Clear(extension);
        if (ProjectRecoverySession.SupportsClipboardImages(extension))
        {
            QueueClipboardCleanup();
            recoverySession?.PruneClipboardImages(GetClipboardSourcePaths());
        }
    }

    private IEnumerable<string?> GetClipboardSourcePaths() =>
        VisualPackView.ClipboardSourcePaths.Concat(completePackView?.ClipboardSourcePaths ?? [])
            .Append(ColorPackView.CommunityCoverPath).Append(loginPackView?.CommunityCoverPath);

    internal string StoreCommunityCover(System.Windows.Media.Imaging.BitmapSource cover) =>
        VisualPackView.StoreCommunityCover(cover);

    internal void QueueClipboardCleanup()
    {
        if (!isInitialized || clipboardCleanupQueued) return;

        clipboardCleanupQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            clipboardCleanupQueued = false;
            if (isInitialized) VisualPackView.PruneClipboardImages(GetClipboardSourcePaths());
        }));
    }

    private static readonly string RecentProjectsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AnikiPackCreator", "RefonteTest", "recent-projects.json");

    private readonly List<string> recentProjects = LoadRecentProjects();

    private static List<string> LoadRecentProjects()
    {
        try
        {
            if (!File.Exists(RecentProjectsFile)) return new();
            var paths = System.Text.Json.JsonSerializer.Deserialize<string[]>(File.ReadAllText(RecentProjectsFile)) ?? [];
            return paths.Where(path => File.Exists(path) && GetProjectTab(path) is not null)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(5).ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return new();
        }
    }


    internal void RememberProject(string path)
    {
        if (GetProjectTab(path) is null) return;

        recentProjects.RemoveAll(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase));
        recentProjects.Insert(0, path);
        if (recentProjects.Count > 5) recentProjects.RemoveAt(5);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RecentProjectsFile)!);
            File.WriteAllText(RecentProjectsFile, System.Text.Json.JsonSerializer.Serialize(recentProjects));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(exception.Message);
        }
    }

    private static string? GetProjectTab(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".avpc" => "Visual",
        ".aspc" => "Sound",
        ".acpc" => "Color",
        ".alpc" => "Login",
        ".acmp" => "Complete",
        _ => null
    };

    // Every Open project window lists all kinds of projects first, then its own types
    internal static string ProjectFilter(string? ownFilterKey = null) =>
        Loc.Get("RedesignProjectFiles") + "|*.avpc;*.aspc;*.acpc;*.alpc;*.acmp"
        + (ownFilterKey is null ? string.Empty : "|" + Loc.Get(ownFilterKey));

    // Opens the section matching the file. False for other files (JSON): the current section reads them
    internal static bool OpenInMatchingSection(Window owner, string path)
    {
        if (owner is not PackCreatorWindow shell || GetProjectTab(path) is null) return false;
        shell.OpenProjectFile(path);
        return true;
    }

    internal void OpenProjectFile(string path, bool recovery = false)
    {
        var tab = GetProjectTab(path);
        if (tab is null) return;

        openingCompleteProject = tab == "Complete";
        try { NavigateToPack(tab); }
        finally { openingCompleteProject = false; }
        switch (tab)
        {
            case "Visual": VisualPackView.OpenProjectFile(path, recovery); break;
            case "Sound": SoundPackView.OpenProjectFile(path, recovery); break;
            case "Color": ColorPackView.OpenProjectFile(path, recovery); break;
            case "Login": loginPackView?.OpenProjectFile(path, recovery); break;
            case "Complete": completePackView?.OpenProjectFile(path, recovery); break;
        }
    }

    internal void NavigateToPack(string? pack)
    {
        var tab = pack switch
        {
            "Sound" => SoundPackTab,
            "Color" => ColorPackTab,
            "Login" => LoginPackTab,
            "Complete" => CompletePackTab,
            _ => VisualPackTab
        };
        tab.IsChecked = true;
    }

    private void VisualPackTabChecked(object sender, RoutedEventArgs e)
    {
        if (!isInitialized)
        {
            return;
        }

        ShowVisualPack();
    }

    private void SoundPackTabChecked(object sender, RoutedEventArgs e)
    {
        if (!isInitialized)
        {
            return;
        }

        ShowSoundPack();
    }

    private void ColorPackTabChecked(object sender, RoutedEventArgs e)
    {
        if (!isInitialized)
        {
            return;
        }

        ShowColorPack();
    }

    private void LoginPackTabChecked(object sender, RoutedEventArgs e)
    {
        if (!isInitialized)
        {
            return;
        }

        ShowLoginPack();
    }

    private void CompletePackTabChecked(object sender, RoutedEventArgs e)
    {
        if (!isInitialized)
        {
            return;
        }

        ShowCompletePack();
    }

    private void HelpTabChecked(object sender, RoutedEventArgs e)
    {
        if (!isInitialized) return;

        SoundPackView.Deactivate();
        ColorPackView.Deactivate();
        loginPackView?.Deactivate();
        VisualPackView.Visibility = Visibility.Collapsed;
        SoundPackView.Visibility = Visibility.Collapsed;
        ColorPackView.Visibility = Visibility.Collapsed;
        LoginPackHost.Visibility = Visibility.Collapsed;
        CompletePackHost.Visibility = Visibility.Collapsed;
        AboutHost.Visibility = Visibility.Collapsed;
        if (HelpHost.Content is null)
        {
            var help = new AboutWindow();
            help.ShowHelp();
            HelpHost.Content = help;
        }
        SettingsView.Visibility = Visibility.Collapsed;
        HelpHost.Visibility = Visibility.Visible;
        Title = Loc.Format("CreatorWindowTitle", Loc.Get("RedesignHelp"));
    }

    private void SettingsTabChecked(object sender, RoutedEventArgs e)
    {
        if (!isInitialized) return;

        SoundPackView.Deactivate();
        ColorPackView.Deactivate();
        loginPackView?.Deactivate();
        VisualPackView.Visibility = Visibility.Collapsed;
        SoundPackView.Visibility = Visibility.Collapsed;
        ColorPackView.Visibility = Visibility.Collapsed;
        LoginPackHost.Visibility = Visibility.Collapsed;
        CompletePackHost.Visibility = Visibility.Collapsed;
        AboutHost.Visibility = Visibility.Collapsed;
        HelpHost.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Visible;
        SettingsView.Refresh();
        Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabSettings"));
    }

    internal void OpenPlayniteSettings()
    {
        SettingsTab.IsChecked = true;
        SettingsView.FocusPlaynite();
    }

    private void HomeTabChecked(object sender, RoutedEventArgs e)
    {
        if (!isInitialized)
        {
            return;
        }

        ShowHome();
    }

    private void ShowVisualPack()
    {
        SoundPackView.Deactivate();
        ColorPackView.Deactivate();
        loginPackView?.Deactivate();
        VisualPackView.Visibility = Visibility.Visible;
        SoundPackView.Visibility = Visibility.Collapsed;
        ColorPackView.Visibility = Visibility.Collapsed;
        LoginPackHost.Visibility = Visibility.Collapsed;
        CompletePackHost.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Collapsed;
        HelpHost.Visibility = Visibility.Collapsed;
        AboutHost.Visibility = Visibility.Collapsed;
        Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabVisualPack"));
    }

    private void ShowSoundPack()
    {
        ColorPackView.Deactivate();
        loginPackView?.Deactivate();
        VisualPackView.Visibility = Visibility.Collapsed;
        SoundPackView.Visibility = Visibility.Visible;
        ColorPackView.Visibility = Visibility.Collapsed;
        LoginPackHost.Visibility = Visibility.Collapsed;
        CompletePackHost.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Collapsed;
        HelpHost.Visibility = Visibility.Collapsed;
        AboutHost.Visibility = Visibility.Collapsed;
        Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabSoundPack"));
    }

    private void ShowColorPack()
    {
        SoundPackView.Deactivate();
        loginPackView?.Deactivate();
        VisualPackView.Visibility = Visibility.Collapsed;
        SoundPackView.Visibility = Visibility.Collapsed;
        ColorPackView.Visibility = Visibility.Visible;
        LoginPackHost.Visibility = Visibility.Collapsed;
        CompletePackHost.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Collapsed;
        HelpHost.Visibility = Visibility.Collapsed;
        AboutHost.Visibility = Visibility.Collapsed;
        Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabColorPack"));
    }

    // Shared by normal navigation and restored Complete Pack child projects.
    private LoginPackWindow EnsureLoginPackView()
    {
        if (loginPackView is null)
        {
            loginPackView = new LoginPackWindow();
        }

        if (!ReferenceEquals(LoginPackHost.Content, loginPackView))
        {
            LoginPackHost.Content = loginPackView;
        }

        return loginPackView;
    }

    private void ShowLoginPack()
    {
        try
        {
            SoundPackView.Deactivate();
            ColorPackView.Deactivate();

            var loginView = EnsureLoginPackView();

            VisualPackView.Visibility = Visibility.Collapsed;
            SoundPackView.Visibility = Visibility.Collapsed;
            ColorPackView.Visibility = Visibility.Collapsed;
            CompletePackHost.Visibility = Visibility.Collapsed;
            SettingsView.Visibility = Visibility.Collapsed;
            HelpHost.Visibility = Visibility.Collapsed;
            AboutHost.Visibility = Visibility.Collapsed;
            LoginPackHost.Visibility = Visibility.Visible;
            loginView.Activate();
            Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabLoginPack"));
        }
        catch (Exception exception)
        {
            LoginPackHost.Visibility = Visibility.Collapsed;
            CompletePackHost.Visibility = Visibility.Collapsed;
            SettingsView.Visibility = Visibility.Collapsed;
            HelpHost.Visibility = Visibility.Collapsed;
            AboutHost.Visibility = Visibility.Collapsed;
            VisualPackView.Visibility = Visibility.Visible;
            VisualPackTab.IsChecked = true;
            Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabVisualPack"));

            CreatorDialog.Show(
                this,
                Loc.Get("LoginViewCouldNotOpen") + "\n\n" + exception,
                "Aniki Pack Creator",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void ShowCompletePack()
    {
        try
        {
            SoundPackView.Deactivate();
            ColorPackView.Deactivate();
            loginPackView?.Deactivate();

            if (completePackView is null)
            {
                completePackView = new CompletePackWindow();
            }

            if (!ReferenceEquals(CompletePackHost.Content, completePackView))
            {
                CompletePackHost.Content = completePackView;
            }

            VisualPackView.Visibility = Visibility.Collapsed;
            SoundPackView.Visibility = Visibility.Collapsed;
            ColorPackView.Visibility = Visibility.Collapsed;
            LoginPackHost.Visibility = Visibility.Collapsed;
            CompletePackHost.Visibility = Visibility.Visible;
            SettingsView.Visibility = Visibility.Collapsed;
            HelpHost.Visibility = Visibility.Collapsed;
            AboutHost.Visibility = Visibility.Collapsed;
            Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabCompletePack"));
            if (!openingCompleteProject) completePackView.RefreshCurrentDrafts();
        }
        catch (Exception exception)
        {
            CompletePackHost.Visibility = Visibility.Collapsed;
            VisualPackView.Visibility = Visibility.Visible;
            VisualPackTab.IsChecked = true;
            Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabVisualPack"));
            CreatorDialog.Show(
                this,
                Loc.Get("CompleteViewCouldNotOpen") + "\n\n" + exception,
                "Aniki Pack Creator",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void ShowHome()
    {
        try
        {
            SoundPackView.Deactivate();
            ColorPackView.Deactivate();
            loginPackView?.Deactivate();

            if (aboutView is null)
            {
                aboutView = new AboutWindow();
            }

            if (!ReferenceEquals(AboutHost.Content, aboutView))
            {
                AboutHost.Content = aboutView;
            }

            VisualPackView.Visibility = Visibility.Collapsed;
            SoundPackView.Visibility = Visibility.Collapsed;
            ColorPackView.Visibility = Visibility.Collapsed;
            LoginPackHost.Visibility = Visibility.Collapsed;
            CompletePackHost.Visibility = Visibility.Collapsed;
            SettingsView.Visibility = Visibility.Collapsed;
            HelpHost.Visibility = Visibility.Collapsed;
            AboutHost.Visibility = Visibility.Visible;
            aboutView.RefreshPlayniteSetup();
            aboutView.ShowRecentProjects(recentProjects.Where(File.Exists));
            Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabHome"));
        }
        catch (Exception exception)
        {
            SettingsView.Visibility = Visibility.Collapsed;
            HelpHost.Visibility = Visibility.Collapsed;
            AboutHost.Visibility = Visibility.Collapsed;
            VisualPackView.Visibility = Visibility.Visible;
            VisualPackTab.IsChecked = true;
            Title = Loc.Format("CreatorWindowTitle", Loc.Get("TabVisualPack"));
            CreatorDialog.Show(
                this,
                Loc.Get("HomeViewCouldNotOpen") + "\n\n" + exception,
                "Aniki Pack Creator",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        var hasUnsavedChanges = VisualPackView.HasUnsavedChanges
            || SoundPackView.HasUnsavedChanges
            || ColorPackView.HasUnsavedChanges
            || (completePackView?.HasUnsavedChanges ?? false)
            || (loginPackView?.HasUnsavedChanges ?? false);

        if (restartForUpdate && downloadedUpdate is { } update)
        {
            if (hasUnsavedChanges)
            {
                e.Cancel = true;
                CreatorDialog.Show(this, Loc.Get("UpdateSaveProjects"), Loc.Get("UpdateTitle"),
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                installedAppUpdate.ApplyOnExit(update);
            }
            catch (Exception exception)
            {
                e.Cancel = true;
                System.Diagnostics.Debug.WriteLine(exception);
                CreatorDialog.Show(this, Loc.Get("UpdateApplyFailed"), Loc.Get("UpdateTitle"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            if (!e.Cancel) SaveWindowPlacement();
            return;
        }

        if (!hasUnsavedChanges)
        {
            SaveWindowPlacement();
            return;
        }

        var result = CreatorDialog.Show(
            this,
            Loc.Get("CloseWithUnsavedProjectsMessage"),
            Loc.Get("UnsavedChangesTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            e.Cancel = true;
        }
        else
        {
            SaveWindowPlacement();
        }
    }

    private void WindowClosed(object? sender, EventArgs e)
    {
        isInitialized = false;
        updateCancellation.Cancel();
        recoveryTimer.Stop();
        recoverySession?.Finish();
        ClearCompleteGuidance();
        VisualPackView.OnHostClosed();
        SoundPackView.OnHostClosed();
        ColorPackView.OnHostClosed();
        completePackView?.OnHostClosed();
        loginPackView?.OnHostClosed();
    }


    private void MinimizeButtonClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButtonClick(object sender, RoutedEventArgs e)
    {
        ToggleMaximizeRestore();
    }

    private void CloseButtonClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void WindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Normal) isFullscreen = false;
        UpdateMaximizeButton();
        UpdateWindowCorners();
    }

    private void UpdateWindowCorners()
    {
        var chrome = WindowChrome.GetWindowChrome(this);
        var normal = WindowState == WindowState.Normal;
        if (chrome is not null)
        {
            if (chrome.IsFrozen)
            {
                chrome = (WindowChrome)chrome.Clone();
                WindowChrome.SetWindowChrome(this, chrome);
            }
            chrome.CornerRadius = new CornerRadius(normal ? 8 : 0);
            // WPF clips maximized windows with a zero glass frame to the work area.
            chrome.GlassFrameThickness = isFullscreen ? new Thickness(0, 0, 0, 1) : new Thickness(0);
        }
        NativeWindowAppearance.SetRoundedCorners(this, normal);
    }

    private void ToggleMaximizeRestore()
    {
        if (isFullscreen)
        {
            ExitFullscreen();
            return;
        }

        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void EnterFullscreen()
    {
        windowStateBeforeFullscreen = WindowState;
        // Re-enter maximized state so Windows queries the full monitor bounds.
        WindowState = WindowState.Normal;
        isFullscreen = true;
        WindowState = WindowState.Maximized;
    }

    private void ExitFullscreen()
    {
        isFullscreen = false;
        WindowState = WindowState.Normal;
        WindowState = windowStateBeforeFullscreen;
    }

    private void UpdateMaximizeButton()
    {
        if (MaximizeGlyph == null)
        {
            return;
        }

        var isMaximized = WindowState == WindowState.Maximized;
        MaximizeGlyph.Text = isMaximized ? "\uE923" : "\uE922";
        MaximizeButton.ToolTip = Loc.Get(isMaximized ? "CreatorRestore" : "CreatorMaximize");
    }

    private void HeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsClickOnButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximizeRestore();
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private static bool IsClickOnButton(DependencyObject? source)
    {
        var current = source;
        while (current != null)
        {
            if (current is ButtonBase)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private void WindowSourceInitialized(object? sender, EventArgs e)
    {
        NativeWindowAppearance.Apply(this);
        var handle = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(handle);
        source?.AddHook(WindowMessageHook);
        UpdateWindowCorners();
    }

    private IntPtr WindowMessageHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmGetMinMaxInfo)
        {
            handled = ApplyMonitorBoundsToMaximizedWindow(hwnd, lParam);
        }

        return IntPtr.Zero;
    }

    private bool ApplyMonitorBoundsToMaximizedWindow(IntPtr hwnd, IntPtr lParam)
    {
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            return false;
        }

        var monitorInfo = new MonitorInfo
        {
            Size = Marshal.SizeOf<MonitorInfo>()
        };

        if (!GetMonitorInfo(monitor, ref monitorInfo))
        {
            return false;
        }

        var minMaxInfo = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        var monitorArea = monitorInfo.MonitorArea;
        var bounds = isFullscreen ? monitorArea : monitorInfo.WorkArea;

        minMaxInfo.MaxPosition.X = bounds.Left - monitorArea.Left;
        minMaxInfo.MaxPosition.Y = bounds.Top - monitorArea.Top;
        minMaxInfo.MaxSize.X = bounds.Right - bounds.Left;
        minMaxInfo.MaxSize.Y = bounds.Bottom - bounds.Top;

        Marshal.StructureToPtr(minMaxInfo, lParam, false);
        return true;
    }

    private bool TryRestoreWindowPlacement()
    {
        var preferences = CreatorPreferences.Current;
        if (!preferences.RememberWindowPlacement || preferences.WindowPlacement is not { Width: > 0, Height: > 0 } saved)
            return false;

        var screen = Screen.AllScreens.FirstOrDefault(candidate => candidate.DeviceName == saved.Monitor);
        var workArea = (screen ?? Screen.PrimaryScreen)?.WorkingArea;
        if (workArea is not { Width: > 0, Height: > 0 } area) return false;

        var handle = new WindowInteropHelper(this).Handle;
        var dpi = VisualTreeHelper.GetDpi(this);
        var width = Math.Clamp(saved.Width, Math.Min(area.Width, (int)Math.Ceiling(MinWidth * dpi.DpiScaleX)), area.Width);
        var height = Math.Clamp(saved.Height, Math.Min(area.Height, (int)Math.Ceiling(MinHeight * dpi.DpiScaleY)), area.Height);
        var x = screen is null ? (area.Width - width) / 2 : Math.Clamp(saved.X, 0, area.Width - width);
        var y = screen is null ? (area.Height - height) / 2 : Math.Clamp(saved.Y, 0, area.Height - height);

        if (area.Width < MinWidth * dpi.DpiScaleX) MinWidth = area.Width / dpi.DpiScaleX;
        if (area.Height < MinHeight * dpi.DpiScaleY) MinHeight = area.Height / dpi.DpiScaleY;

        const uint noZOrderOrActivate = 0x0014;
        if (!SetWindowPos(handle, IntPtr.Zero, area.Left + x, area.Top + y, width, height, noZOrderOrActivate))
            return false;

        return true;
    }

    private void SaveWindowPlacement()
    {
        var preferences = CreatorPreferences.Current;
        if (!isInitialized || !preferences.RememberWindowPlacement) return;

        var handle = new WindowInteropHelper(this).Handle;
        var screen = Screen.FromHandle(handle);
        var bounds = RestoreBounds;
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        var placement = new CreatorWindowPlacement(
            screen.DeviceName,
            (int)Math.Round(bounds.Left * dpi.DpiScaleX) - screen.WorkingArea.Left,
            (int)Math.Round(bounds.Top * dpi.DpiScaleY) - screen.WorkingArea.Top,
            (int)Math.Round(bounds.Width * dpi.DpiScaleX),
            (int)Math.Round(bounds.Height * dpi.DpiScaleY));

        if (placement == preferences.WindowPlacement) return;
        try { CreatorPreferences.Save(preferences with { WindowPlacement = placement }); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    private void EnsureWindowFitsCurrentWorkArea()
    {
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        var workArea = GetCurrentMonitorWorkAreaInDips();
        if (workArea.Width <= 0 || workArea.Height <= 0)
        {
            return;
        }

        var availableWidth = Math.Max(1.0, workArea.Width - (StartupWorkAreaMargin * 2.0));
        var availableHeight = Math.Max(1.0, workArea.Height - (StartupWorkAreaMargin * 2.0));

        var requestedWidth = double.IsNaN(Width) ? ActualWidth : Width;
        var requestedHeight = double.IsNaN(Height) ? ActualHeight : Height;
        var targetWidth = Math.Min(requestedWidth, availableWidth);
        var targetHeight = Math.Min(requestedHeight, availableHeight);

        if (MinWidth > targetWidth)
        {
            MinWidth = targetWidth;
        }

        if (MinHeight > targetHeight)
        {
            MinHeight = targetHeight;
        }

        Width = targetWidth;
        Height = targetHeight;
        Left = workArea.Left + ((workArea.Width - targetWidth) / 2.0);
        Top = workArea.Top + ((workArea.Height - targetHeight) / 2.0);
    }

    private Rect GetCurrentMonitorWorkAreaInDips()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return SystemParameters.WorkArea;
        }

        var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            return SystemParameters.WorkArea;
        }

        var monitorInfo = new MonitorInfo
        {
            Size = Marshal.SizeOf<MonitorInfo>()
        };

        if (!GetMonitorInfo(monitor, ref monitorInfo))
        {
            return SystemParameters.WorkArea;
        }

        var source = HwndSource.FromHwnd(handle);
        var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var topLeft = transform.Transform(new Point(monitorInfo.WorkArea.Left, monitorInfo.WorkArea.Top));
        var bottomRight = transform.Transform(new Point(monitorInfo.WorkArea.Right, monitorInfo.WorkArea.Bottom));

        return new Rect(topLeft, bottomRight);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo monitorInfo);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect MonitorArea;
        public NativeRect WorkArea;
        public uint Flags;
    }


    internal bool ConfirmRestoredChildProjectsCanReplaceCurrent()
    {
        var hasUnsavedChanges = VisualPackView.HasUnsavedChanges
            || SoundPackView.HasUnsavedChanges
            || ColorPackView.HasUnsavedChanges
            || (loginPackView?.HasUnsavedChanges ?? false);

        if (!hasUnsavedChanges)
        {
            return true;
        }

        return CreatorDialog.Show(
            this,
            Loc.Get("UnsavedChangesMessage"),
            Loc.Get("UnsavedChangesTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }

    internal void LoadRestoredChildProjects(IReadOnlyList<string> childProjectPaths)
    {
        foreach (var projectPath in childProjectPaths)
        {
            switch (Path.GetExtension(projectPath).ToLowerInvariant())
            {
                case ".avpc":
                    VisualPackView.LoadRestoredProjectFromComplete(projectPath);
                    break;

                case ".aspc":
                    SoundPackView.LoadRestoredProjectFromComplete(projectPath);
                    break;

                case ".acpc":
                    ColorPackView.LoadRestoredProjectFromComplete(projectPath);
                    break;

                case ".alpc":
                    EnsureLoginPackView().LoadRestoredProjectFromComplete(projectPath);
                    break;
            }
        }
    }

    internal bool HasCurrentDraft(PackArchiveKind kind) => kind switch
    {
        PackArchiveKind.Visual => VisualPackView.HasCompleteDraft,
        PackArchiveKind.Sound => SoundPackView.HasCompleteDraft,
        PackArchiveKind.Color => ColorPackView.HasCompleteDraft,
        PackArchiveKind.Login => loginPackView?.HasCompleteDraft == true,
        _ => false
    };

    private string? CurrentDraftId(PackArchiveKind kind) => kind switch
    {
        PackArchiveKind.Visual => VisualPackView.CompleteDraftId,
        PackArchiveKind.Sound => SoundPackView.CompleteDraftId,
        PackArchiveKind.Color => ColorPackView.CompleteDraftId,
        PackArchiveKind.Login => loginPackView?.CompleteDraftId,
        _ => null
    };

    internal bool IsCurrentDraft(CompletePackDraft draft) => string.Equals(CurrentDraftId(draft.Kind), draft.Id, StringComparison.OrdinalIgnoreCase);

    internal CompletePackDraft? CaptureCurrentDraft(PackArchiveKind kind, bool allowEmpty = false) => kind switch
    {
        PackArchiveKind.Visual => VisualPackView.CaptureCompleteDraft(allowEmpty),
        PackArchiveKind.Sound => SoundPackView.CaptureCompleteDraft(allowEmpty),
        PackArchiveKind.Color => ColorPackView.CaptureCompleteDraft(allowEmpty),
        PackArchiveKind.Login => loginPackView?.CaptureCompleteDraft(allowEmpty),
        _ => null
    };

    internal bool EditCompleteDraft(CompletePackDraft draft, bool linked)
    {
        if (!linked || !IsCurrentDraft(draft))
        {
            bool dirty = draft.Kind switch
            {
                PackArchiveKind.Visual => VisualPackView.HasUnsavedChanges,
                PackArchiveKind.Sound => SoundPackView.HasUnsavedChanges,
                PackArchiveKind.Color => ColorPackView.HasUnsavedChanges,
                PackArchiveKind.Login => loginPackView?.HasUnsavedChanges == true,
                _ => false
            };
            if ((dirty || HasCurrentDraft(draft.Kind)) && CreatorDialog.Show(this, Loc.Get("CompleteDraftReplaceWarning"), Loc.Get("UnsavedChangesTitle"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
            var extension = draft.Kind switch { PackArchiveKind.Visual => ".avpc", PackArchiveKind.Sound => ".aspc", PackArchiveKind.Color => ".acpc", _ => ".alpc" };
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);
            try
            {
                File.WriteAllText(path, draft.ToEditorJson());
                switch (draft.Kind)
                {
                    case PackArchiveKind.Visual: VisualPackView.LoadCompleteDraft(path); break;
                    case PackArchiveKind.Sound: SoundPackView.LoadCompleteDraft(path); break;
                    case PackArchiveKind.Color: ColorPackView.LoadCompleteDraft(path); break;
                    case PackArchiveKind.Login: EnsureLoginPackView().LoadCompleteDraft(path); break;
                }
            }
            finally { File.Delete(path); }
        }
        NavigateToPack(draft.Kind.ToString());
        bool metadata = draft.ContentErrors().Count == 0;
        switch (draft.Kind)
        {
            case PackArchiveKind.Visual: VisualPackView.ShowCompleteDraftStep(metadata); break;
            case PackArchiveKind.Sound: SoundPackView.ShowCompleteDraftStep(metadata); break;
            case PackArchiveKind.Color: ColorPackView.ShowCompleteDraftStep(metadata); break;
            case PackArchiveKind.Login: loginPackView?.ShowCompleteDraftStep(metadata); break;
        }
        ShowCompleteGuidance(draft, metadata);
        return true;
    }

    private void ReturnToCompleteClick(object sender, RoutedEventArgs e) => NavigateToPack("Complete");

    private void CompleteGuidanceTabChecked(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Controls.RadioButton { GroupName: "CreatorTabs" })
            UpdateNavigationLayout();

        if (completeGuidanceTab is not null &&
            e.OriginalSource is System.Windows.Controls.RadioButton { GroupName: "CreatorTabs" } tab &&
            !ReferenceEquals(tab, completeGuidanceTab))
        {
            ClearCompleteGuidance();
        }
    }

    private void NavigationHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) UpdateNavigationLayout();
    }

    private void UpdateNavigationLayout()
    {
        if (NavigationHeader.ActualWidth <= 0) return;

        var tabs = NavigationTabs.Children.OfType<System.Windows.Controls.RadioButton>().ToArray();
        var widths = tabs.ToDictionary(tab => tab, MeasureNavigationControl);
        var available = NavigationHeader.ActualWidth - MeasureNavigationControl(WindowControls);
        var total = widths.Values.Sum();
        var overflow = total > available;
        var visible = tabs.ToHashSet();
        if (overflow)
        {
            var remaining = available - MeasureNavigationControl(NavigationMore);
            visible.Clear();
            foreach (var tab in tabs.Where(tab => tab == HomeTab || tab.IsChecked == true))
            {
                visible.Add(tab);
                remaining -= widths[tab];
            }
            foreach (var tab in tabs.Where(tab => tab != HomeTab && tab.IsChecked != true))
            {
                if (widths[tab] > remaining) break;
                visible.Add(tab);
                remaining -= widths[tab];
            }
        }

        foreach (var tab in tabs)
            tab.Visibility = visible.Contains(tab) ? Visibility.Visible : Visibility.Collapsed;
        NavigationMore.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;

    }

    private static double MeasureNavigationControl(FrameworkElement element)
    {
        var visibility = element.Visibility;
        element.Visibility = Visibility.Visible;
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = element.DesiredSize.Width;
        element.Visibility = visibility;
        return width;
    }

    private void NavigationMoreClick(object sender, RoutedEventArgs e)
    {
        var menu = NavigationMore.ContextMenu;
        menu.PlacementTarget = NavigationMore;
        menu.Items.Clear();
        foreach (var tab in NavigationTabs.Children.OfType<System.Windows.Controls.RadioButton>())
        {
            if (tab.Visibility == Visibility.Visible) continue;
            var item = new System.Windows.Controls.MenuItem { Header = tab.Content, Style = menu.ItemContainerStyle };
            item.Click += (_, _) => tab.IsChecked = true;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void ClearCompleteGuidance()
    {
        foreach (var cleanup in completeGuidanceCleanup) cleanup();
        completeGuidanceCleanup.Clear();
        completeGuidanceTab = null;
        if (FindName("ReturnToCompleteButton") is Button button) button.Visibility = Visibility.Collapsed;
    }

    private void ShowCompleteGuidance(CompletePackDraft draft, bool metadata)
    {
        ClearCompleteGuidance();
        completeGuidanceTab = draft.Kind switch
        {
            PackArchiveKind.Visual => VisualPackTab,
            PackArchiveKind.Sound => SoundPackTab,
            PackArchiveKind.Color => ColorPackTab,
            PackArchiveKind.Login => LoginPackTab,
            _ => null
        };
        if (completeGuidanceTab is null || completeGuidanceTab.IsChecked != true) return;
        if (FindName("ReturnToCompleteButton") is Button button) button.Visibility = Visibility.Visible;
        if (!metadata) return;

        FrameworkElement? editor = draft.Kind switch
        {
            PackArchiveKind.Visual => VisualPackView,
            PackArchiveKind.Sound => SoundPackView,
            PackArchiveKind.Color => ColorPackView,
            PackArchiveKind.Login => loginPackView,
            _ => null
        };
        if (editor is null) return;
        if (editor.FindName("ExportWorkspace") is FrameworkElement workspace && workspace.Visibility != Visibility.Visible) return;
        var validation = PackValidationService.ValidateCommon(draft.Kind, draft.Id, draft.Name, draft.Author,
            draft.Version, draft.Description, draft.PreviewPath, PackValidationOperation.Export);
        if (validation.IsValid) return;

        var warning = new SolidColorBrush(Color.FromRgb(212, 182, 124));
        System.Windows.Controls.TextBox? firstInvalid = null;
        void WatchField(string name, Func<string, bool> valid)
        {
            if (editor.FindName(name) is not System.Windows.Controls.TextBox field) return;
            var original = field.ReadLocalValue(System.Windows.Controls.Control.BorderBrushProperty);
            void Update()
            {
                if (!valid(field.Text)) field.SetValue(System.Windows.Controls.Control.BorderBrushProperty, warning);
                else if (original == DependencyProperty.UnsetValue) field.ClearValue(System.Windows.Controls.Control.BorderBrushProperty);
                else field.SetValue(System.Windows.Controls.Control.BorderBrushProperty, original);
            }
            System.Windows.Controls.TextChangedEventHandler handler = (_, _) => Update();
            field.TextChanged += handler;
            completeGuidanceCleanup.Add(() =>
            {
                field.TextChanged -= handler;
                if (original == DependencyProperty.UnsetValue) field.ClearValue(System.Windows.Controls.Control.BorderBrushProperty);
                else field.SetValue(System.Windows.Controls.Control.BorderBrushProperty, original);
            });
            if (!valid(field.Text)) firstInvalid ??= field;
            Update();
        }

        WatchField("PackNameTextBox", value => !string.IsNullOrWhiteSpace(value));
        WatchField("AuthorTextBox", value => !string.IsNullOrWhiteSpace(value));
        WatchField("VersionTextBox", PackValidationService.IsValidVersion);
        WatchField("DescriptionTextBox", value => !string.IsNullOrWhiteSpace(value) && value.Length <= 160);

        // Aperçu : signaler une image manquante ou invalide.
        if (editor.FindName("CommunityDropZone") is System.Windows.Controls.Border dropZone &&
            editor.FindName("CommunityPreviewImage") is System.Windows.Controls.Image image)
        {
            var original = dropZone.ReadLocalValue(System.Windows.Controls.Border.BorderBrushProperty);
            void UpdatePreview(bool valid)
            {
                if (!valid) dropZone.SetValue(System.Windows.Controls.Border.BorderBrushProperty, warning);
                else if (original == DependencyProperty.UnsetValue) dropZone.ClearValue(System.Windows.Controls.Border.BorderBrushProperty);
                else dropZone.SetValue(System.Windows.Controls.Border.BorderBrushProperty, original);
            }
            bool previewValid = false;
            try
            {
                CommunityPreviewService.ValidatePreviewFile(draft.PreviewPath ?? string.Empty);
                previewValid = image.Source is not null;
            }
            catch (Exception) { }
            UpdatePreview(previewValid);
            var descriptor = DependencyPropertyDescriptor.FromProperty(System.Windows.Controls.Image.SourceProperty,
                typeof(System.Windows.Controls.Image));
            EventHandler handler = (_, _) => UpdatePreview(image.Source is not null);
            descriptor?.AddValueChanged(image, handler);
            completeGuidanceCleanup.Add(() =>
            {
                descriptor?.RemoveValueChanged(image, handler);
                if (original == DependencyProperty.UnsetValue) dropZone.ClearValue(System.Windows.Controls.Border.BorderBrushProperty);
                else dropZone.SetValue(System.Windows.Controls.Border.BorderBrushProperty, original);
            });
        }

        var target = firstInvalid;
        var selectedTab = completeGuidanceTab;
        if (target is not null)
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
            {
                if (ReferenceEquals(completeGuidanceTab, selectedTab) && target.IsVisible)
                {
                    target.BringIntoView();
                    target.Focus();
                }
            }));
        }
    }
}
