using System.Windows;
using System.Windows.Controls;
using AnikiVisualPackCreator.Services;
using Microsoft.Win32;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator;

public partial class PlayniteSettingsView : UserControl
{
    private bool refreshing;
    public PlayniteSettingsView()
    {
        InitializeComponent();
        var version = typeof(PlayniteSettingsView).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        ApplicationVersionText.Text = Loc.Format("AboutVersion", version);
    }

    internal void Refresh()
    {
        refreshing = true;
        var preferences = CreatorPreferences.Current;
        DefaultMode.IsChecked = preferences.Appearance == CreatorAppearance.Default;
        LightMode.IsChecked = preferences.Appearance == CreatorAppearance.Light;
        DarkMode.IsChecked = preferences.Appearance == CreatorAppearance.Dark;
        SystemMode.IsChecked = preferences.Appearance == CreatorAppearance.System;
        StartMaximized.IsChecked = preferences.StartMaximized;
        RememberWindowPlacement.IsChecked = preferences.RememberWindowPlacement;
        ShowRecent.IsChecked = preferences.ShowRecentProjects;
        OfferProjectSave.IsChecked = preferences.OfferProjectSaveOnExport;
        CheckStartupUpdates.IsChecked = preferences.CheckUpdatesOnStartup;
        var savedLanguage = preferences.Language ?? "system";
        var languageChoices = LanguageChoices.Children.OfType<System.Windows.Controls.RadioButton>();
        var selectedLanguage = languageChoices.FirstOrDefault(choice => Equals(choice.Tag, savedLanguage)) ?? LanguageSystem;
        selectedLanguage.IsChecked = true;
        LanguageRestartHint.Visibility = Loc.ResolveLanguage(preferences.Language) == Loc.ActiveLanguage
            ? Visibility.Collapsed : Visibility.Visible;
        ExportDirectoryPath.Text = preferences.ExportDirectory ?? Loc.Get("SettingsExportSystem");
        ResetExportButton.IsEnabled = preferences.ExportDirectory is not null;
        refreshing = false;

        var saved = PlayniteInstallation.ReadOverride();
        var executable = saved ?? PlayniteInstallation.Detect();
        FolderPath.Text = Path.GetDirectoryName(executable) ?? string.Empty;
        ResetButton.IsEnabled = saved is not null;
        var status = PlayniteInstallation.IsExecutable(executable)
            ? saved is null ? "SettingsPlayniteDetected" : "SettingsPlayniteCustom"
            : saved is null ? "SettingsPlayniteMissing" : "SettingsPlayniteInvalidFolder";
        DetectionStatus.SetResourceReference(TextBlock.TextProperty, status);
    }

    internal void FocusPlaynite() => PlayniteCard.BringIntoView();

    private void AppearanceChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || refreshing || sender is not System.Windows.Controls.RadioButton { Tag: string value }) return;
        if (Enum.TryParse<CreatorAppearance>(value, out var appearance))
            SavePreferences(CreatorPreferences.Current with { Appearance = appearance });
    }

    private void StartupChanged(object sender, RoutedEventArgs e) => SavePreferences(CreatorPreferences.Current with
    {
        StartMaximized = StartMaximized.IsChecked == true,
        RememberWindowPlacement = RememberWindowPlacement.IsChecked == true,
        ShowRecentProjects = ShowRecent.IsChecked == true,
        CheckUpdatesOnStartup = CheckStartupUpdates.IsChecked == true
    });

    private void OfferProjectSaveChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || refreshing) return;
        SavePreferences(CreatorPreferences.Current with { OfferProjectSaveOnExport = OfferProjectSave.IsChecked == true });
    }

    private void LanguageChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || refreshing || sender is not System.Windows.Controls.RadioButton { Tag: string value }) return;
        SavePreferences(CreatorPreferences.Current with { Language = value == "system" ? null : value });
    }

    private void SavePreferences(CreatorPreferences preferences)
    {
        try
        {
            var appearanceChanged = preferences.Appearance != CreatorPreferences.Current.Appearance;
            CreatorPreferences.Save(preferences);
            if (appearanceChanged) CreatorTheme.Apply();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            CreatorDialog.Show(Window.GetWindow(this), exception.Message, Loc.Get("TabSettings"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        Refresh();
    }

    private void ChooseExportFolderClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = Loc.Get("SettingsPlayniteBrowse"),
            InitialDirectory = CreatorPreferences.Current.ExportInitialDirectory
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            SavePreferences(CreatorPreferences.Current with { ExportDirectory = dialog.FolderName });
    }

    private void ResetExportFolderClick(object sender, RoutedEventArgs e) =>
        SavePreferences(CreatorPreferences.Current with { ExportDirectory = null });

    private async void CheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        if (!CheckUpdatesButton.IsEnabled || Window.GetWindow(this) is not PackCreatorWindow creator) return;

        CheckUpdatesButton.IsEnabled = false;
        UpdateStatusTextBlock.Text = Loc.Get("HomeCheckingUpdates");
        UpdateStatusTextBlock.Visibility = Visibility.Visible;
        try
        {
            var available = await creator.CheckForUpdatesAsync(userInitiated: true);
            UpdateStatusTextBlock.Text = Loc.Get(available ? "UpdateSeeBanner" : "HomeUpToDate");
        }
        catch
        {
            UpdateStatusTextBlock.Text = Loc.Get("HomeUpdateCheckFailed");
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void BrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Loc.Get("SettingsPlayniteBrowse") };
        if (Directory.Exists(FolderPath.Text)) dialog.InitialDirectory = FolderPath.Text;
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        var executable = Path.Combine(dialog.FolderName, PlayniteInstallation.ExecutableName);
        if (!PlayniteInstallation.IsExecutable(executable))
        {
            ShowError(Loc.Get("SettingsPlayniteInvalidFolder"));
            return;
        }

        Save(executable);
    }

    private void ResetClick(object sender, RoutedEventArgs e) => Save(null);

    private void Save(string? executable)
    {
        try
        {
            PlayniteInstallation.SaveOverride(executable);
            Refresh();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowError(exception.Message);
        }
    }

    private void ShowError(string message) => CreatorDialog.Show(Window.GetWindow(this), message,
        Loc.Get("SettingsPlayniteFolder"), MessageBoxButton.OK, MessageBoxImage.Error);
}
