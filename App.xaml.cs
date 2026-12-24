using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using Image = System.Windows.Controls.Image;
using Microsoft.Win32;
using AnikiVisualPackCreator.Services;

namespace AnikiVisualPackCreator;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);

        EventManager.RegisterClassHandler(typeof(Image), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => RenderOptions.SetBitmapScalingMode((Image)sender, BitmapScalingMode.Fant)));
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => RenderOptions.SetBitmapScalingMode((Window)sender, BitmapScalingMode.Fant)));

        try
        {
            CreatorPreferences.Load();
            Loc.Initialize(CreatorPreferences.Current.Language);
            CreatorTheme.Apply();
            SystemEvents.UserPreferenceChanged += WindowsPreferencesChanged;

            var window = new PackCreatorWindow();
            MainWindow = window;
            window.Show();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"{Loc.Get("StartupCouldNotStart")}\n\n{exception}",
                Loc.Get("StartupErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= WindowsPreferencesChanged;
        base.OnExit(e);
    }

    private void WindowsPreferencesChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (CreatorPreferences.Current.Appearance == CreatorAppearance.System && !Dispatcher.HasShutdownStarted)
            _ = Dispatcher.BeginInvoke(CreatorTheme.Apply);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            MessageBox.Show(
                $"{Loc.Get("CreatorUnhandledError")}\n\n{e.Exception}",
                "Aniki Pack Creator",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
        }

        e.Handled = true;
    }
}
