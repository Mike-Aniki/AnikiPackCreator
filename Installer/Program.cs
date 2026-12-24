using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using Microsoft.Win32;

namespace AnikiPackCreatorInstaller;

internal static class Program
{
    [STAThread]
    private static void Main() => new Application().Run(new SetupWindow());
}

public partial class SetupWindow : Window
{
    private const string ProductId = "MikeAniki.AnikiPackCreator";
    private bool installing;
    private string? launcher;

    public SetupWindow()
    {
        InitializeComponent();
        WindowCaption.Text = Translate("Installation", "Setup", "Instalación", "Installation", "Instalação", "Instalação");
        FolderLabel.Text = Translate("Dossier d’installation", "Installation folder", "Carpeta de instalación",
            "Installationsordner", "Pasta de instalação", "Pasta de instalação");
        FolderPath.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductId);
        BrowseButton.Content = Translate("Changer le dossier", "Change folder", "Cambiar la carpeta",
            "Ordner ändern", "Alterar pasta", "Alterar pasta");
        InstallButton.Content = Translate("Installer", "Install", "Instalar", "Installieren", "Instalar", "Instalar");
        AutomationProperties.SetName(CloseButton, Translate("Fermer", "Close", "Cerrar",
            "Schließen", "Fechar", "Fechar"));
        Closing += (_, args) => args.Cancel = installing;
    }

    private void HeaderPressed(object sender, MouseButtonEventArgs args)
    {
        if (args.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void CloseClick(object sender, RoutedEventArgs args) => Close();

    private void Browse(object sender, RoutedEventArgs args)
    {
        var picker = new OpenFolderDialog { Title = BrowseButton.Content.ToString() };
        if (Directory.Exists(FolderPath.Text)) picker.InitialDirectory = FolderPath.Text;
        if (picker.ShowDialog(this) != true) return;
        FolderPath.Text = picker.FolderName;
        StatusPanel.Visibility = Visibility.Collapsed;
    }

    private async void InstallOrOpen(object sender, RoutedEventArgs args)
    {
        if (launcher is { } executable)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo(executable)
                {
                    WorkingDirectory = Path.GetDirectoryName(executable)!
                }) ?? throw new InvalidOperationException();
                Close();
            }
            catch (Exception exception)
            {
                StatusText.Text = Translate("Impossible d’ouvrir le Creator.", "Could not open the Creator.", "No se pudo abrir Creator.",
                    "Der Creator konnte nicht geöffnet werden.", "Não foi possível abrir o Creator.", "Não foi possível abrir o Creator.") +
                    " " + exception.Message;
            }
            return;
        }

        var temp = Path.Combine(Path.GetTempPath(), ProductId, Guid.NewGuid().ToString("N"));
        var setup = Path.Combine(temp, "Setup.exe");
        installing = true;
        CloseButton.IsEnabled = false;
        StatusPanel.Visibility = Visibility.Visible;
        InstallButton.IsEnabled = BrowseButton.IsEnabled = false;
        StatusText.Text = Translate("Préparation de l’installation…", "Preparing installation…", "Preparando la instalación…",
            "Installation wird vorbereitet …", "Preparando a instalação…", "A preparar a instalação…");
        InstallProgress.IsIndeterminate = true;
        InstallProgress.Visibility = Visibility.Visible;
        try
        {
            var destination = Path.GetFullPath(FolderPath.Text);
            if (!CanInstallTo(destination))
            {
                StatusText.Text = Translate("Choisis un dossier vide pour installer le Creator.",
                    "Choose an empty folder to install the Creator.", "Elige una carpeta vacía para instalar Creator.",
                    "Wählen Sie für die Installation des Creators einen leeren Ordner.",
                    "Escolha uma pasta vazia para instalar o Creator.", "Escolha uma pasta vazia para instalar o Creator.");
                return;
            }

            Directory.CreateDirectory(temp);
            await Task.Run(async () =>
            {
                using var package = typeof(SetupWindow).Assembly.GetManifestResourceStream("CreatorSetup.exe")
                    ?? throw new InvalidDataException("CreatorSetup.exe");
                await using var target = File.Create(setup);
                await package.CopyToAsync(target);
            });
            StatusText.Text = Translate("Installation en cours…", "Installing…", "Instalando…",
                "Wird installiert …", "Instalando…", "A instalar…");
            using var process = Process.Start(CreateLaunchInfo(setup, destination)) ?? throw new InvalidOperationException();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new InvalidOperationException($"Setup ({process.ExitCode})");
            launcher = FindLauncher(destination)
                ?? throw new InvalidOperationException(Translate("Le raccourci de lancement est introuvable.",
                    "The app launcher could not be found.", "No se encontró el iniciador de la aplicación.",
                    "Die Startdatei wurde nicht gefunden.", "O atalho do aplicativo não foi encontrado.",
                    "O atalho da aplicação não foi encontrado."));
            StatusText.Text = Translate("Installation terminée.", "Installation complete.", "Instalación completada.",
                "Installation abgeschlossen.", "Instalação concluída.", "Instalação concluída.");
            InstallButton.Content = Translate("Ouvrir Aniki Pack Creator", "Open Aniki Pack Creator", "Abrir Aniki Pack Creator",
                "Aniki Pack Creator öffnen", "Abrir Aniki Pack Creator", "Abrir Aniki Pack Creator");
            InstallProgress.IsIndeterminate = false;
            InstallProgress.Value = InstallProgress.Maximum;
        }
        catch (Exception exception)
        {
            StatusText.Text = Translate("L’installation a échoué.", "Installation failed.", "La instalación falló.",
                "Installation fehlgeschlagen.", "A instalação falhou.", "A instalação falhou.") +
                " " + exception.Message;
        }
        finally
        {
            try
            {
                File.Delete(setup);
                if (Directory.Exists(temp)) Directory.Delete(temp);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            installing = false;
            InstallButton.IsEnabled = true;
            BrowseButton.IsEnabled = launcher is null;
            CloseButton.IsEnabled = true;
            InstallProgress.Visibility = launcher is not null ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    internal static string? FindLauncher(string destination)
    {
        if (!File.Exists(Path.Combine(destination, "current", "AnikiPackCreator.exe"))) return null;
        return new[] { "Aniki Pack Creator.exe", "AnikiPackCreator.exe" }
            .Select(name => Path.Combine(destination, name))
            .FirstOrDefault(File.Exists);
    }

    internal static bool CanInstallTo(string destination)
    {
        if (File.Exists(destination)) return false;
        if (!Directory.Exists(destination) || !Directory.EnumerateFileSystemEntries(destination).Any()) return true;
        var manifest = Path.Combine(destination, "current", "sq.version");
        return File.Exists(Path.Combine(destination, "Update.exe")) &&
            File.Exists(manifest) && File.ReadAllText(manifest).Contains($"<id>{ProductId}</id>", StringComparison.OrdinalIgnoreCase);
    }

    internal static ProcessStartInfo CreateLaunchInfo(string setup, string destination)
    {
        var start = new ProcessStartInfo(setup) { WorkingDirectory = Path.GetDirectoryName(setup)! };
        start.ArgumentList.Add("--silent");
        start.ArgumentList.Add("--installto");
        start.ArgumentList.Add(destination);
        return start;
    }

    private static string Translate(string french, string english, string spanish, string german,
        string brazilianPortuguese, string europeanPortuguese) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
        {
            "fr" => french,
            "es" => spanish,
            "de" => german,
            "pt" => CultureInfo.CurrentUICulture.Name == "pt-BR" ? brazilianPortuguese : europeanPortuguese,
            _ => english
        };
}
