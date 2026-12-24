using System.Diagnostics;
using AnikiVisualPackCreator.Services;
using System.Windows;
using System.Windows.Controls;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator;

public partial class AboutWindow : UserControl
{
    private const string DiscordUrl = "https://discord.gg/BrtABqe";
    private const string KofiUrl = "https://ko-fi.com/mikeaniki";
    private const string CreatorGitHubUrl = "https://github.com/Mike-Aniki/AnikiPackCreator";
    private const string ThemeGitHubUrl = "https://github.com/Mike-Aniki/Aniki-ReMake";

    public AboutWindow()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 680;
            AdaptivePackLayout.PlaceBelow(OpenProjectButton, narrow, 1, 2);
            OpenProjectButton.HorizontalAlignment = narrow ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Stretch;
            if (!narrow) OpenProjectButton.Margin = new Thickness(12, 0, 0, 0);

            var stackSupport = e.NewSize.Width < 960;
            AdaptivePackLayout.PlaceBelow(SupportSidebar, stackSupport, 2);
            Grid.SetColumnSpan(SupportMainPanel, stackSupport ? 3 : 1);
            SupportGuideGrid.Columns = narrow ? 1 : 2;
            RecentProjectsList.Tag = narrow ? 1 : e.NewSize.Width < 1000 ? 2 : 3;
        };
        var version = typeof(AboutWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        VersionTextBlock.Text = Loc.Format("AboutVersion", version);
    }

    private void PackTilesSizeChanged(object sender, SizeChangedEventArgs e) =>
        PackTiles.Columns = e.NewSize.Width < 520 ? 1 : e.NewSize.Width < 850 ? 2 : 4;

    internal void RefreshPlayniteSetup()
    {
        var executable = PlayniteInstallation.ReadOverride() ?? PlayniteInstallation.Detect();
        var ready = PlayniteInstallation.IsExecutable(executable);
        PlayniteSetupTitle.Text = Loc.Get(ready ? "HomePlayniteReady" : "HomePlayniteSetup");
        PlayniteSetupHint.Text = ready ? Path.GetDirectoryName(executable) : Loc.Get("HomePlayniteSetupHint");
    }

    private void ConfigurePlayniteClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is PackCreatorWindow creator) creator.OpenPlayniteSettings();
    }

    internal void ShowHelp()
    {
        HomeContent.Visibility = Visibility.Collapsed;
        HelpContent.Visibility = Visibility.Visible;
    }

    internal void ShowRecentProjects(IEnumerable<string> paths)
    {
        var showRecent = CreatorPreferences.Current.ShowRecentProjects;
        RecentProjectsPanel.Visibility = RecentProjectsDivider.Visibility =
            showRecent ? Visibility.Visible : Visibility.Collapsed;
        if (!showRecent) return;

        var projects = paths.Select(path =>
        {
            var (key, illustration) = System.IO.Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".aspc" => ("TabSoundPack", "AudioPack.png"),
                ".acpc" => ("TabColorPack", "ColorPack.png"),
                ".alpc" => ("TabLoginPack", "LoginPack.png"),
                ".acmp" => ("TabCompletePack", "CompletePack.png"),
                _ => ("TabVisualPack", "VisualPack.png")
            };
            string modified;
            try
            {
                modified = Loc.Format("RedesignRecentModified", System.IO.File.GetLastWriteTime(path).ToString("d"));
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                modified = string.Empty;
            }
            return new
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(path),
                Path = path,
                Kind = Loc.Get(key),
                Illustration = new System.Windows.Media.Imaging.BitmapImage(new Uri($"pack://application:,,,/AnikiPackCreator;component/Assets/Home/{illustration}", UriKind.Absolute)),
                Modified = modified
            };
        }).ToArray();
        RecentProjectsList.ItemsSource = projects;
        RecentProjectsEmpty.Visibility = projects.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenProjectClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is not PackCreatorWindow shell) return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.Get("RedesignOpenProject"),
            Filter = PackCreatorWindow.ProjectFilter()
        };

        if (dialog.ShowDialog(shell) == true) shell.OpenProjectFile(dialog.FileName);
    }

    private void OpenRecentProjectClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path } && Window.GetWindow(this) is PackCreatorWindow shell)
        {
            shell.OpenProjectFile(path);
        }
    }

    private void OpenPackClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is PackCreatorWindow creatorWindow)
        {
            creatorWindow.NavigateToPack((sender as System.Windows.Controls.Button)?.Tag as string);
        }
    }

    private const string CommunityGitHubUrl = "https://github.com/Mike-Aniki/AnikiCommunityPacks";
    private const string HelperGitHubUrl = "https://github.com/Mike-Aniki/AnikiHelper";
    private string supportGuideUrl = CreatorGitHubUrl;

    private void SupportGuideClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string guide }) return;
        var count = guide switch
        {
            "Create" => 5,
            "Install" => 4,
            "Share" => 5,
            "Update" => 4,
            "Remove" => 3,
            "Faq" => 5,
            _ => 0
        };
        if (count == 0) return;
        var key = "Support" + guide;
        SupportGuideTitle.Text = Loc.Get(key + "Title");
        SupportGuideIntro.Text = Loc.Get(key + "Desc");
        SupportGuideSteps.ItemsSource = Enumerable.Range(1, count).Select(index =>
        {
            var title = Loc.Get(key + index + "Title");
            var isNumbered = guide != "Faq";
            var prefix = index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ". ";
            if (isNumbered && title.StartsWith(prefix, StringComparison.Ordinal))
                title = title.Substring(prefix.Length);

            return new
            {
                Number = index,
                IsNumbered = isNumbered,
                Title = title,
                Body = Loc.Get(key + index + "Body")
            };
        }).ToArray();
        supportGuideUrl = guide is "Share" or "Update" or "Remove"
            ? CommunityGitHubUrl + "/blob/main/CONTRIBUTING.md"
            : guide == "Install" ? HelperGitHubUrl : CreatorGitHubUrl;
        SupportOverview.Visibility = Visibility.Collapsed;
        SupportGuidePanel.Visibility = Visibility.Visible;
        PageScrollViewer.ScrollToTop();
    }

    private void SupportBackClick(object sender, RoutedEventArgs e)
    {
        SupportGuidePanel.Visibility = Visibility.Collapsed;
        SupportOverview.Visibility = Visibility.Visible;
        PageScrollViewer.ScrollToTop();
    }

    private void SupportGuideLinkClick(object sender, RoutedEventArgs e) => OpenUrl(supportGuideUrl);
    private void CommunityGitHubClick(object sender, RoutedEventArgs e) => OpenUrl(CommunityGitHubUrl);
    private void HelperGitHubClick(object sender, RoutedEventArgs e) => OpenUrl(HelperGitHubUrl);

    private void DiscordClick(object sender, RoutedEventArgs e) => OpenUrl(DiscordUrl);
    private void KofiClick(object sender, RoutedEventArgs e) => OpenUrl(KofiUrl);
    private void CreatorGitHubClick(object sender, RoutedEventArgs e) => OpenUrl(CreatorGitHubUrl);
    private void ThemeGitHubClick(object sender, RoutedEventArgs e) => OpenUrl(ThemeGitHubUrl);

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            CreatorDialog.Show(
                Window.GetWindow(this),
                Loc.Get("AboutLinkOpenError") + "\n\n" + exception.Message,
                "Aniki Pack Creator",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
