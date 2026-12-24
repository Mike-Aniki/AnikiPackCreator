using System.IO.Compression;
using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Services;

internal static class CompletePackThemePreview
{
    internal static void Prepare(string directory, IReadOnlyList<PackArchiveInfo> archives,
        IReadOnlyList<CompletePackDraft> drafts, Action<string> report)
    {
        var index = 0;
        var total = archives.Count + drafts.Count;
        foreach (var archive in archives)
        {
            ProcessingWindow.ReportItem(report, archive.Name, ++index, total);
            CopyArchiveAssets(archive, directory);
        }
        foreach (var draft in drafts)
        {
            ProcessingWindow.ReportItem(report, draft.Name, ++index, total);
            draft.WriteThemePreview(directory);
        }
        LoginPackExportService.ValidateVideoFile(Path.Combine(directory, "Login.mp4"));
    }

    private static void CopyArchiveAssets(PackArchiveInfo info, string directory)
    {
        using var archive = ZipFile.OpenRead(info.SourcePath);
        switch (info.Kind)
        {
            case PackArchiveKind.Visual:
                foreach (var asset in VisualPackAssetDefinition.All)
                    CopyEntry(archive, directory, asset.FileName, 40L * 1024 * 1024, !asset.Optional);
                break;
            case PackArchiveKind.Login:
                CopyEntry(archive, directory, "Login.mp4", 50L * 1024 * 1024, required: true);
                break;
            case PackArchiveKind.Sound:
                var targets = SoundPackSoundDefinition.All.Append(SoundPackSoundDefinition.LegacyWarning)
                    .Select(definition => definition.TargetPath).Concat(
                        ["audio/HomeHubOpen.wav", "audio/HomeHubClose.wav"]);
                var copied = 0;
                foreach (var target in targets)
                {
                    if (CopyEntry(archive, directory, target, 100L * 1024 * 1024, required: false)) copied++;
                }
                if (!File.Exists(Path.Combine(directory, "OpenPanel.wav")) &&
                    CopyEntry(archive, directory, "audio/ChangeDisplay.wav", 100L * 1024 * 1024,
                        required: false, destinationName: "OpenPanel.wav")) copied++;
                if (copied == 0) throw new InvalidDataException(Loc.Get("SoundValidationAtLeastOne"));
                break;
            case PackArchiveKind.Color:
                CopyEntry(archive, directory, "colors.xaml", 3L * 1024 * 1024, required: true);
                break;
        }
    }

    private static bool CopyEntry(ZipArchive archive, string directory, string target,
        long limit, bool required, string? destinationName = null)
    {
        var matches = archive.Entries.Where(entry => string.Equals(entry.FullName.Replace('\\', '/'),
            target, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0)
        {
            if (!required) return false;
            throw new InvalidDataException(Loc.Format("ServiceGeneratedZipMissingFile", target));
        }
        var entry = matches[0];
        if (matches.Length != 1 || entry.Length == 0 || entry.Length > limit)
            throw new InvalidDataException(Loc.Format("PackThemeTestInvalidEntry", target));

        using var source = entry.Open();
        using var destination = File.Create(Path.Combine(directory, destinationName ?? Path.GetFileName(target)));
        var buffer = new byte[128 * 1024];
        long written = 0;
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            ProcessingWindow.CheckCancellation();
            written += read;
            if (written > entry.Length) throw new InvalidDataException(Loc.Format("PackThemeTestInvalidEntry", target));
            destination.Write(buffer, 0, read);
        }
        if (written != entry.Length) throw new InvalidDataException(Loc.Format("PackThemeTestInvalidEntry", target));
        return true;
    }
}
