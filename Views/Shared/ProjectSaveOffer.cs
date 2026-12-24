using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using TextBox = System.Windows.Controls.TextBox;
using CheckBox = System.Windows.Controls.CheckBox;

namespace AnikiVisualPackCreator;

/// <summary>
/// After a successful export or Community share, keeps a project file next to the ZIP
/// so the pack can be updated later: silently re-saves a known project with changes,
/// or offers to save a project that was never saved.
/// </summary>
internal static class ProjectSaveOffer
{
    /// <param name="saveTo">Saves the project to the given path, or to the current project path when null.</param>
    internal static void AfterExport(Window owner, string? currentProjectPath, bool isDirty, string exportFolder,
        string packName, string extension, Func<string?, bool> saveTo)
    {
        if (!string.IsNullOrWhiteSpace(currentProjectPath))
        {
            if (isDirty) saveTo(null);
            return;
        }

        if (!CreatorPreferences.Current.OfferProjectSaveOnExport || !Directory.Exists(exportFolder)) return;

        var path = UniquePath(exportFolder, SafeFileName(packName), extension);
        var (save, dontAskAgain) = Ask(owner, Path.GetFileName(path), exportFolder);
        if (dontAskAgain)
        {
            try { CreatorPreferences.Save(CreatorPreferences.Current with { OfferProjectSaveOnExport = false }); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
        if (save) saveTo(path);
    }

    private static (bool Save, bool DontAskAgain) Ask(Window owner, string fileName, string folder)
    {
        var title = Loc.Get("ProjectSaveOfferTitle");
        var window = CreatorDialog.Create(owner, title, 540);
        var body = new StackPanel { Margin = new Thickness(22, 0, 22, 22) };
        var message = new TextBox
        {
            Text = Loc.Format("ProjectSaveOfferMessage", fileName, folder), IsReadOnly = true,
            BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent,
            FontSize = 14, TextWrapping = TextWrapping.Wrap
        };
        message.SetResourceReference(TextBox.ForegroundProperty, "MutedTextBrush");
        body.Children.Add(message);
        var dontAsk = new CheckBox { Content = Loc.Get("ProjectSaveOfferDontAsk"), Margin = new Thickness(0, 14, 0, 0) };
        dontAsk.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextBrush");
        body.Children.Add(dontAsk);

        var save = false;
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var skip = CreatorDialog.Action(Loc.Get("ProjectSaveOfferSkip"));
        skip.Margin = new Thickness(6, 4, 0, 0);
        skip.Click += (_, _) => window.Close();
        var confirm = CreatorDialog.Action(Loc.Get("ProjectSaveOfferSave"), "DialogPrimary");
        confirm.Margin = new Thickness(6, 4, 0, 0);
        confirm.IsDefault = true;
        confirm.Click += (_, _) => { save = true; window.Close(); };
        actions.Children.Add(skip);
        actions.Children.Add(confirm);
        body.Children.Add(actions);

        window.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; window.Close(); } };
        window.Content = CreatorDialog.Frame(window, title, body);
        window.Loaded += (_, _) => confirm.Focus();
        CreatorDialog.ShowModal(window);
        return (save, dontAsk.IsChecked == true);
    }

    private static string UniquePath(string folder, string stem, string extension)
    {
        var candidate = Path.Combine(folder, stem + extension);
        for (var index = 2; File.Exists(candidate) || Directory.Exists(candidate); index++)
            candidate = Path.Combine(folder, $"{stem} ({index}){extension}");
        return candidate;
    }

    private static string SafeFileName(string value)
    {
        var name = string.IsNullOrWhiteSpace(value) ? "AnikiPack" : value.Trim();
        foreach (var character in Path.GetInvalidFileNameChars()) name = name.Replace(character, '_');
        name = name.TrimEnd('.');
        return string.IsNullOrWhiteSpace(name) ? "AnikiPack" : name;
    }
}
