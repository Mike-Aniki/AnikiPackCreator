using System.Windows;
using AnikiVisualPackCreator.Models;
using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator;

internal static class PlaynitePackImport
{
    private static bool importing;

    internal static async Task ImportAsync(Window owner, PackArchiveKind kind, Action<string> generateZip, Action<string> setStatus)
    {
        if (importing) return;

        importing = true;
        try
        {
            if (!PlaynitePackImportRequest.TryGetLaunchTarget(owner, out var executable)) return;
            using var request = new PlaynitePackImportRequest();
            generateZip(request.ZipPath);
            setStatus(Loc.Get("PlayniteImportWaiting"));
            await request.SendAsync(executable, kind);
            if (owner.IsLoaded)
            {
                setStatus(string.Empty);
                CreatorDialog.Show(owner, Loc.Get("PlayniteImportSucceeded"), Loc.Get("PlayniteImportAction"),
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (OperationCanceledException)
        {
            setStatus(Loc.Get("ProcessingCancelled"));
        }
        catch (Exception exception)
        {
            if (owner.IsLoaded)
            {
                setStatus(string.Empty);
                CreatorDialog.Show(owner, $"{Loc.Get("PlayniteImportFailed")}\n\n{exception.Message}",
                    Loc.Get("PlayniteImportAction"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally
        {
            importing = false;
        }
    }
}
