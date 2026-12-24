using AnikiVisualPackCreator.Models;
using System.Text.Json;

namespace AnikiVisualPackCreator.Services;

internal static class RecentPackExports
{
    private static readonly string HistoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AnikiPackCreator", "RefonteTest", "recent-exports.json");

    private static List<string> Load()
    {
        try
        {
            return File.Exists(HistoryPath)
                ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(HistoryPath)) ?? new()
                : new();
        }
        catch { return new(); }
    }

    internal static void Remember(string path)
    {
        try
        {
            if (!File.Exists(path) || !string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase)) return;
            path = Path.GetFullPath(path);
            var paths = Load().Where(File.Exists).Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).ToList();
            paths.Insert(0, path);
            Directory.CreateDirectory(Path.GetDirectoryName(HistoryPath)!);
            File.WriteAllText(HistoryPath, JsonSerializer.Serialize(paths.Take(40).ToArray()));
        }
        catch { }
    }

    internal static IReadOnlyList<PackArchiveInfo> GetRecent(PackArchiveKind kind)
    {
        var result = new List<PackArchiveInfo>();
        foreach (var path in Load().Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).Take(40))
        {
            try
            {
                result.Add(PackArchiveInspectorService.Inspect(path, kind));
                if (result.Count >= 6) break;
            }
            catch { }
        }
        return result;
    }
}
