using System.Windows;
using AnikiVisualPackCreator.Models;
using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator;

/// <summary>
/// Restore ZIP: a ZIP restored before offers its existing project, instead of one more folder each time.
/// </summary>
internal static class PackRestorePrompt
{
    /// <summary>Null when the user cancels.</summary>
    internal static PackRestoreResult? Run(Window owner, string zipPath, PackArchiveKind kind)
    {
        var existing = ProcessingWindow.Run<PackRestoreResult?>(owner, Loc.Get("ProcessingRestore"),
            _ => PackRestoreService.FindExisting(zipPath, kind));
        if (existing is not null)
        {
            var answer = CreatorDialog.Show(owner, Loc.Format("RestoreExistingPrompt", existing.RestoreDirectory),
                Loc.Get("RestoreExistingTitle"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes) return existing;
            if (answer != MessageBoxResult.No) return null;
        }

        return ProcessingWindow.Run<PackRestoreResult>(owner, Loc.Get("ProcessingRestore"),
            _ => PackRestoreService.Restore(zipPath, kind));
    }
}
