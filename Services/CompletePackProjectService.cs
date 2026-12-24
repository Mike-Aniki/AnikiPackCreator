using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Text.Json;

namespace AnikiVisualPackCreator.Services;

public static class CompletePackProjectService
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
        string? visualPackPath,
        string? loginPackPath,
        string? soundPackPath,
        string? colorPackPath,
        IReadOnlyCollection<CompletePackDraft>? drafts = null)
    {
        var projectDirectory = Path.GetDirectoryName(projectPath) ?? Environment.CurrentDirectory;
        Directory.CreateDirectory(projectDirectory);

        var document = new CompletePackProjectDocument
        {
            FormatVersion = drafts is { Count: > 0 } ? 2 : 1,
            Drafts = drafts?.Select(d => MapDraftPaths(d, value =>
                MakePortablePath(projectDirectory, VisualPackClipboardImages.CopyToProject(projectPath, value)))).ToList() ?? [],
            PackId = packId?.Trim() ?? string.Empty,
            PackName = packName?.Trim() ?? string.Empty,
            Author = author?.Trim() ?? string.Empty,
            Version = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version.Trim(),
            Description = description?.Trim() ?? string.Empty,
            CommunityPreviewPath = MakePortablePath(projectDirectory,
                VisualPackClipboardImages.CopyToProject(projectPath, communityPreviewPath)),
            VisualPackPath = MakePortablePath(projectDirectory, visualPackPath),
            LoginPackPath = MakePortablePath(projectDirectory, loginPackPath),
            SoundPackPath = MakePortablePath(projectDirectory, soundPackPath),
            ColorPackPath = MakePortablePath(projectDirectory, colorPackPath)
        };

        File.WriteAllText(projectPath, JsonSerializer.Serialize(document, JsonOptions));
    }

    public static CompletePackProjectDocument Load(string projectPath)
    {
        var json = File.ReadAllText(projectPath);
        var document = JsonSerializer.Deserialize<CompletePackProjectDocument>(json, JsonOptions)
            ?? throw new InvalidDataException(Loc.Get("ServiceCompleteProjectEmptyInvalid"));

        if (document.FormatVersion is not (1 or 2))
        {
            throw new InvalidDataException(Loc.Format("ServiceUnsupportedFormatVersion", document.FormatVersion));
        }

        document.PackId ??= string.Empty;
        document.PackName ??= string.Empty;
        document.Author ??= string.Empty;
        document.Version = string.IsNullOrWhiteSpace(document.Version) ? "1.0.0" : document.Version.Trim();
        document.Description ??= string.Empty;

        var projectDirectory = Path.GetDirectoryName(projectPath) ?? Environment.CurrentDirectory;
        if (!string.IsNullOrWhiteSpace(document.CommunityPreviewPath) && !Path.IsPathRooted(document.CommunityPreviewPath))
            document.CommunityPreviewPath = Path.GetFullPath(Path.Combine(projectDirectory, document.CommunityPreviewPath));
        document.VisualPackPath = ResolvePortablePath(projectDirectory, document.VisualPackPath);
        document.LoginPackPath = ResolvePortablePath(projectDirectory, document.LoginPackPath);
        document.SoundPackPath = ResolvePortablePath(projectDirectory, document.SoundPackPath);
        document.ColorPackPath = ResolvePortablePath(projectDirectory, document.ColorPackPath);

        document.Drafts ??= [];
        if (document.Drafts.Any(d => d.Kind is not (PackArchiveKind.Visual or PackArchiveKind.Login or PackArchiveKind.Sound or PackArchiveKind.Color))
            || document.Drafts.GroupBy(d => d.Kind).Any(g => g.Count() > 1))
            throw new InvalidDataException(Loc.Get("ServiceCompleteProjectEmptyInvalid"));
        document.Drafts = document.Drafts.Select(d => MapDraftPaths(d, value => ResolvePortablePath(projectDirectory, value))).ToList();
        return document;
    }

    private static CompletePackDraft MapDraftPaths(CompletePackDraft source, Func<string?, string?> map)
    {
        var copy = JsonSerializer.Deserialize<CompletePackDraft>(JsonSerializer.Serialize(source))!;
        copy.PreviewPath = map(copy.PreviewPath);
        copy.VideoPath = map(copy.VideoPath);
        foreach (var asset in copy.Assets) asset.SourcePath = map(asset.SourcePath);
        foreach (var sound in copy.Sounds) sound.SourcePath = map(sound.SourcePath);
        return copy;
    }

    private static string? ResolvePortablePath(string projectDirectory, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Path.IsPathRooted(value)
            ? value
            : Path.GetFullPath(Path.Combine(projectDirectory, value));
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
