using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.IO;
using System.Text.Json;

namespace AnikiVisualPackCreator.Services;

public static class SoundPackProjectService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static void Save(
        string projectPath,
        string packId,
        string packName,
        string author,
        string version,
        string description,
        string? communityPreviewPath,
        IEnumerable<SoundPackSoundState> sounds)
    {
        var projectDirectory = Path.GetDirectoryName(projectPath) ?? Environment.CurrentDirectory;
        Directory.CreateDirectory(projectDirectory);

        var document = new SoundPackProjectDocument
        {
            PackId = packId?.Trim() ?? string.Empty,
            PackName = packName?.Trim() ?? string.Empty,
            Author = author?.Trim() ?? string.Empty,
            Version = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version.Trim(),
            Description = description?.Trim() ?? string.Empty,
            CommunityPreviewPath = MakePortablePath(projectDirectory, communityPreviewPath),
            Sounds = sounds.Select(sound => new SoundPackSoundProjectState
            {
                Key = sound.Key,
                SourcePath = MakePortablePath(projectDirectory, sound.SourcePath)
            }).ToList()
        };

        File.WriteAllText(projectPath, JsonSerializer.Serialize(document, JsonOptions));
    }

    public static SoundPackProjectDocument Load(string projectPath)
    {
        var json = File.ReadAllText(projectPath);
        var document = JsonSerializer.Deserialize<SoundPackProjectDocument>(json, JsonOptions)
            ?? throw new InvalidDataException(Loc.Get("ServiceSoundProjectEmptyInvalid"));

        if (document.FormatVersion != 1)
        {
            throw new InvalidDataException(Loc.Format("ServiceUnsupportedFormatVersion", document.FormatVersion));
        }

        document.PackId ??= string.Empty;
        document.PackName ??= string.Empty;
        document.Author ??= string.Empty;
        document.Version = string.IsNullOrWhiteSpace(document.Version) ? "1.0.0" : document.Version.Trim();
        document.Description ??= string.Empty;
        document.Sounds ??= [];

        var projectDirectory = Path.GetDirectoryName(projectPath) ?? Environment.CurrentDirectory;
        if (!string.IsNullOrWhiteSpace(document.CommunityPreviewPath) && !Path.IsPathRooted(document.CommunityPreviewPath))
            document.CommunityPreviewPath = Path.GetFullPath(Path.Combine(projectDirectory, document.CommunityPreviewPath));
        foreach (var sound in document.Sounds)
        {
            if (!string.IsNullOrWhiteSpace(sound.SourcePath) && !Path.IsPathRooted(sound.SourcePath))
            {
                sound.SourcePath = Path.GetFullPath(Path.Combine(projectDirectory, sound.SourcePath));
            }
        }

        // Upgrade the old hub cues to the single page-navigation slot.
        if (!document.Sounds.Any(item => item.Key == "change-page" && !string.IsNullOrWhiteSpace(item.SourcePath)))
        {
            var legacy = new[] { "home-hub-open", "home-hub-close" }
                .Select(key => document.Sounds.FirstOrDefault(item => item.Key == key && !string.IsNullOrWhiteSpace(item.SourcePath)))
                .FirstOrDefault(item => item != null);
            if (legacy != null)
            {
                document.Sounds.RemoveAll(item => item.Key == "change-page");
                document.Sounds.Add(new SoundPackSoundProjectState { Key="change-page", SourcePath=legacy.SourcePath });
            }
        }
        var current = document.Sounds.FirstOrDefault(item => string.Equals(item.Key, "open-panel", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.SourcePath));
        var legacyPanel = document.Sounds.FirstOrDefault(item => string.Equals(item.Key, "change-display", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.SourcePath));
        if (current is null && legacyPanel is not null)
        {
            document.Sounds.RemoveAll(item => string.Equals(item.Key, "open-panel", StringComparison.OrdinalIgnoreCase));
            document.Sounds.Add(new SoundPackSoundProjectState { Key = "open-panel", SourcePath = legacyPanel.SourcePath });
        }
        return document;
    }

    private static string? MakePortablePath(string projectDirectory, string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return null;
        }

        try
        {
            return Path.GetRelativePath(projectDirectory, sourcePath);
        }
        catch
        {
            return sourcePath;
        }
    }
}
