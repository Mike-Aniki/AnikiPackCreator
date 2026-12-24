using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Services;

internal static class CompletePackDraftExportService
{
    internal static void Export(string destination, string id, string name, string author, string version,
        string description, string? preview, IReadOnlyCollection<PackArchiveInfo> archives,
        IReadOnlyCollection<CompletePackDraft> drafts, bool separate, Action<string> report)
    {
        var folder = Path.Combine(Path.GetTempPath(), "AnikiPackCreator", Guid.NewGuid().ToString("N"));
        var created = new List<string>();
        var committed = false;
        Directory.CreateDirectory(folder);
        try
        {
            if (archives.Any(a => string.Equals(Path.GetFullPath(a.SourcePath), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)))
                throw new IOException(Loc.Get("CompleteDestinationIsSource"));
            var items = archives.ToDictionary(a => a.Kind, a => PackArchiveInspectorService.ValidateForComplete(a.SourcePath, a.Kind));
            foreach (var draft in drafts)
            {
                ProcessingWindow.CheckCancellation();
                var path = Path.Combine(folder, draft.Kind.ToString().ToLowerInvariant() + ".zip");
                items.Add(draft.Kind, draft.Export(path, report));
            }
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { id };
            foreach (var item in items.Values)
                if (!ids.Add(item.Id)) throw new InvalidDataException(Loc.Format("CompleteValidationDuplicateChildId", item.Id));

            var visual = items[PackArchiveKind.Visual];
            var login = items[PackArchiveKind.Login];
            var sound = items.GetValueOrDefault(PackArchiveKind.Sound);
            var color = items.GetValueOrDefault(PackArchiveKind.Color);
            if (separate)
            {
                var output = Path.GetDirectoryName(Path.GetFullPath(destination))!;
                Directory.CreateDirectory(output);
                var stem = Path.GetFileNameWithoutExtension(destination);
                var copies = items.Values.Select(item => (Item: item, Path: Path.Combine(output, stem + " - " + item.Kind.ToString().ToLowerInvariant() + ".zip"))).ToArray();
                foreach (var copy in copies)
                    if (File.Exists(copy.Path)) throw new IOException(Loc.Format("CompleteSeparateExists", copy.Path));
                foreach (var copy in copies)
                {
                    ProcessingWindow.CheckCancellation();
                    using var input = File.OpenRead(copy.Item.SourcePath);
                    using var target = new FileStream(copy.Path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    created.Add(copy.Path);
                    var buffer = new byte[128 * 1024];
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        ProcessingWindow.CheckCancellation();
                        target.Write(buffer, 0, count);
                    }
                }
            }
            CompletePackExportService.Export(destination, id, name, author, version, description, preview,
                visual, login, sound, color, (step, asset) => ProcessingWindow.ReportItem(report, asset, step, items.Count));
            committed = true;
            foreach (var file in created) RecentPackExports.Remember(file);
        }
        finally
        {
            if (!committed)
                foreach (var file in created) { try { File.Delete(file); } catch { } }
            try { Directory.Delete(folder, true); } catch { }
        }
    }
}
