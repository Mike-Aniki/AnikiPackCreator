using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace AnikiVisualPackCreator.Services;

public static class PackRestoreService
{
    // Written in each restored folder: SHA-256 of the ZIP it comes from
    private const string SourceMarkerName = ".restored-from";

    /// <summary>
    /// Project already restored from this ZIP next to it, or null. Never changes it: it may hold the user's edits.
    /// </summary>
    public static PackRestoreResult? FindExisting(string zipPath, PackArchiveKind kind)
    {
        var rebuiltZip = MultipartPackService.TryReassemble(zipPath);
        try
        {
            var info = PackArchiveInspectorService.Inspect(rebuiltZip ?? zipPath, kind);
            var parent = Path.GetDirectoryName(Path.GetFullPath(zipPath)) ?? Environment.CurrentDirectory;
            var prefix = RestoreFolderName(zipPath, info.Name);
            string? hash = null;
            string? found = null;
            var foundTime = DateTime.MinValue;
            foreach (var directory in Directory.EnumerateDirectories(parent))
            {
                if (!Path.GetFileName(directory).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var project = Directory.EnumerateFiles(directory, "*" + ProjectExtension(kind))
                        .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                    if (project is null) continue;
                    var marker = Path.Combine(directory, SourceMarkerName);
                    var matches = File.Exists(marker)
                        ? File.ReadAllText(marker).Trim() == (hash ??= HashFile(rebuiltZip ?? zipPath))
                        : IsSamePack(project, info.Id, info.Version);
                    var time = File.GetLastWriteTimeUtc(project);
                    if (!matches || time <= foundTime) continue;
                    found = project;
                    foundTime = time;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
                {
                }
            }

            if (found is null) return null;
            var restoreDirectory = Path.GetDirectoryName(found)!;
            var projects = Path.Combine(restoreDirectory, "Projects");
            var children = kind == PackArchiveKind.Complete && Directory.Exists(projects)
                ? Directory.EnumerateDirectories(projects)
                    .Select(directory => Directory.EnumerateFiles(directory)
                        .Where(file => Path.GetExtension(file).ToLowerInvariant() is ".avpc" or ".alpc" or ".aspc" or ".acpc")
                        .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault())
                    .OfType<string>().ToArray()
                : Array.Empty<string>();
            return new PackRestoreResult
            {
                Kind = kind,
                ProjectPath = found,
                RestoreDirectory = restoreDirectory,
                ChildProjectPaths = children,
                Reused = true
            };
        }
        finally
        {
            MultipartPackService.DeleteTemporary(rebuiltZip);
        }
    }

    private static string ProjectExtension(PackArchiveKind kind) => kind switch
    {
        PackArchiveKind.Visual => ".avpc",
        PackArchiveKind.Login => ".alpc",
        PackArchiveKind.Sound => ".aspc",
        PackArchiveKind.Color => ".acpc",
        _ => ".acmp"
    };

    // Folders restored before the marker existed: same pack ID and version
    private static bool IsSamePack(string projectPath, string packId, string version)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(projectPath));
        return document.RootElement.ValueKind == JsonValueKind.Object &&
            string.Equals(ReadString(document.RootElement, "PackId").Trim(), packId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(ReadString(document.RootElement, "Version").Trim(), version, StringComparison.OrdinalIgnoreCase);
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static PackRestoreResult Restore(string zipPath, PackArchiveKind expectedKind)
    {
        // A pack split for a Community upload is rebuilt in a temporary folder first.
        // The restored project is written next to the selected part, and the temporary
        // ZIP is deleted as soon as the restore ends (child ZIPs are extracted into the project).
        var rebuiltZip = MultipartPackService.TryReassemble(zipPath);
        try
        {
            return RestoreCore(rebuiltZip ?? zipPath, zipPath, expectedKind);
        }
        finally
        {
            MultipartPackService.DeleteTemporary(rebuiltZip);
        }
    }

    private static PackRestoreResult RestoreCore(string zipPath, string locationPath, PackArchiveKind expectedKind)
    {
        var info = PackArchiveInspectorService.Inspect(zipPath, expectedKind);
        var restoreDirectory = CreateUniqueRestoreDirectory(locationPath, info.Name);
        Directory.CreateDirectory(restoreDirectory);

        try
        {
            var result = expectedKind switch
            {
                PackArchiveKind.Visual => RestoreVisual(zipPath, restoreDirectory),
                PackArchiveKind.Login => RestoreLogin(zipPath, restoreDirectory),
                PackArchiveKind.Sound => RestoreSound(zipPath, restoreDirectory),
                PackArchiveKind.Color => RestoreColor(zipPath, restoreDirectory),
                PackArchiveKind.Complete => RestoreComplete(zipPath, restoreDirectory),
                _ => throw new ArgumentOutOfRangeException(nameof(expectedKind))
            };
            File.WriteAllText(Path.Combine(restoreDirectory, SourceMarkerName), HashFile(zipPath));
            return result;
        }
        catch
        {
            try
            {
                if (Directory.Exists(restoreDirectory))
                {
                    Directory.Delete(restoreDirectory, recursive: true);
                }
            }
            catch
            {
            }

            throw;
        }
    }

    private static PackRestoreResult RestoreVisual(string zipPath, string restoreDirectory)
    {
        var info = PackArchiveInspectorService.Inspect(zipPath, PackArchiveKind.Visual);
        using var archive = ZipFile.OpenRead(zipPath);
        var assetDirectory = Path.Combine(restoreDirectory, "Assets");
        Directory.CreateDirectory(assetDirectory);

        var states = new List<VisualPackAssetState>();
        foreach (var definition in VisualPackAssetDefinition.All)
        {
            var entry = definition.Optional
                ? FindEntry(archive, definition.FileName)
                : FindRequiredEntry(archive, definition.FileName);

            if (entry is null)
            {
                continue;
            }

            var destination = Path.Combine(assetDirectory, definition.FileName);
            ExtractEntry(entry, destination);

            var bitmap = ImageRenderService.LoadBitmap(destination);
            // Preserve exact exported images when the theme accepts their dimensions.
            // Older packs may contain assets whose dimensions changed in v2; keep those
            // as editable source images so a subsequent export renders them to v2 sizes.
            var isAcceptedSize = definition.AcceptsSize(bitmap.PixelWidth, bitmap.PixelHeight);

            states.Add(new VisualPackAssetState(definition)
            {
                SourcePath = destination,
                IsFinalAsset = isAcceptedSize,
                Zoom = 1.0,
                PanX = 0.0,
                PanY = 0.0,
                FlipHorizontal = false
            });
        }

        var previewPath = ExtractEmbeddedPreview(archive, restoreDirectory);
        var projectPath = Path.Combine(restoreDirectory, MakeSafeFileName(info.Name) + ".avpc");
        VisualPackProjectService.Save(
            projectPath,
            info.Id,
            info.Name,
            info.Author,
            info.Version,
            info.Description,
            previewPath,
            states);

        return new PackRestoreResult
        {
            Kind = PackArchiveKind.Visual,
            ProjectPath = projectPath,
            RestoreDirectory = restoreDirectory
        };
    }

    private static PackRestoreResult RestoreLogin(string zipPath, string restoreDirectory)
    {
        var info = PackArchiveInspectorService.Inspect(zipPath, PackArchiveKind.Login);
        using var archive = ZipFile.OpenRead(zipPath);
        var assetDirectory = Path.Combine(restoreDirectory, "Assets");
        Directory.CreateDirectory(assetDirectory);

        var videoPath = Path.Combine(assetDirectory, "Login.mp4");
        ExtractEntry(FindRequiredEntry(archive, "Login.mp4"), videoPath);
        LoginPackExportService.ValidateVideoFile(videoPath);

        var previewPath = ExtractEmbeddedPreview(archive, restoreDirectory);
        var projectPath = Path.Combine(restoreDirectory, MakeSafeFileName(info.Name) + ".alpc");
        LoginPackProjectService.Save(
            projectPath,
            info.Id,
            info.Name,
            info.Author,
            info.Version,
            info.Description,
            previewPath,
            videoPath);

        return new PackRestoreResult
        {
            Kind = PackArchiveKind.Login,
            ProjectPath = projectPath,
            RestoreDirectory = restoreDirectory
        };
    }

    private static PackRestoreResult RestoreSound(string zipPath, string restoreDirectory)
    {
        var info = PackArchiveInspectorService.Inspect(zipPath, PackArchiveKind.Sound);
        using var archive = ZipFile.OpenRead(zipPath);
        var manifest = ReadManifest(archive, "soundpack.json");
        if (!manifest.TryGetProperty("sounds", out var soundsElement) || soundsElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException(Loc.Get("ServiceGeneratedSoundManifestInvalid"));
        }

        var definitions = SoundPackSoundDefinition.All.Append(SoundPackSoundDefinition.LegacyWarning).ToArray();
        var knownTargets = definitions.ToDictionary(
            definition => definition.TargetPath.Replace('\\', '/'),
            definition => definition, StringComparer.OrdinalIgnoreCase);

        knownTargets["audio/ChangeDisplay.wav"] = knownTargets["audio/OpenPanel.wav"];
        knownTargets["audio/HomeHubOpen.wav"] = knownTargets["audio/ChangePage.wav"];
        knownTargets["audio/HomeHubClose.wav"] = knownTargets["audio/ChangePage.wav"];
        var priorities = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        var assetDirectory = Path.Combine(restoreDirectory, "Assets");
        Directory.CreateDirectory(assetDirectory);
        var extractedByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in soundsElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var key = ReadString(item, "key");
            var target = ReadString(item, "target").Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(target) || !knownTargets.TryGetValue(target, out var known))
            {
                throw new InvalidDataException(Loc.Format("ServiceRestoreUnsupportedSoundTarget", target));
            }

            var priority = string.Equals(target, known.TargetPath, StringComparison.OrdinalIgnoreCase) ? 2
                : string.Equals(target, "audio/HomeHubClose.wav", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            if (priorities.TryGetValue(known.Key, out var previousPriority) && previousPriority >= priority)
                continue;
            var entry = FindRequiredEntry(archive, target);
            var destination = Path.Combine(assetDirectory, known.TargetPath.Replace('/', Path.DirectorySeparatorChar));
            ExtractEntry(entry, destination);

            var temporaryState = new SoundPackSoundState(known) { SourcePath = destination };
            SoundPackExportService.ValidateAudioFile(temporaryState);
            extractedByKey[known.Key] = destination;
            priorities[known.Key] = priority;
        }

        var projectStates = new List<SoundPackSoundProjectState>();
        foreach (var definition in definitions)
        {
            var selectedSource = extractedByKey.GetValueOrDefault(definition.Key);
            if (string.IsNullOrWhiteSpace(selectedSource))
            {
                continue;
            }

            projectStates.Add(new SoundPackSoundProjectState
            {
                Key = definition.Key,
                SourcePath = selectedSource
            });
        }

        if (projectStates.Count == 0)
        {
            throw new InvalidDataException(Loc.Get("ServiceSoundAtLeastOneRequired"));
        }

        var previewPath = ExtractEmbeddedPreview(archive, restoreDirectory);
        var projectPath = Path.Combine(restoreDirectory, MakeSafeFileName(info.Name) + ".aspc");
        WriteSoundProject(projectPath, new SoundPackProjectDocument
        {
            PackId = info.Id,
            PackName = info.Name,
            Author = info.Author,
            Version = info.Version,
            Description = info.Description,
            CommunityPreviewPath = previewPath,
            Sounds = projectStates
        });

        return new PackRestoreResult
        {
            Kind = PackArchiveKind.Sound,
            ProjectPath = projectPath,
            RestoreDirectory = restoreDirectory
        };
    }

    private static PackRestoreResult RestoreColor(string zipPath, string restoreDirectory)
    {
        var info = PackArchiveInspectorService.Inspect(zipPath, PackArchiveKind.Color);
        using var archive = ZipFile.OpenRead(zipPath);
        var manifest = ReadManifest(archive, "colorpack.json");
        if (!manifest.TryGetProperty("masterColors", out var colors) || colors.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(Loc.Get("ServiceGeneratedColorManifestInvalid"));
        }

        var previewPath = ExtractEmbeddedPreview(archive, restoreDirectory);
        var projectPath = Path.Combine(restoreDirectory, MakeSafeFileName(info.Name) + ".acpc");
        var document = new ColorPackProjectDocument
        {
            PackId = info.Id,
            PackName = info.Name,
            Author = info.Author,
            Version = info.Version,
            Description = info.Description,
            CommunityPreviewPath = previewPath,
            ExpertOverrides = manifest.TryGetProperty("expertOverrides", out var overridesElement) &&
                overridesElement.ValueKind == JsonValueKind.Object
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(overridesElement.GetRawText()) ?? new()
                : new(),
            ExtraColors = manifest.TryGetProperty("extraColors", out var extraElement) && extraElement.ValueKind == JsonValueKind.Object
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(extraElement.GetRawText()) ?? new()
                : new(),
            AutomaticColors = manifest.TryGetProperty("automaticColors", out var automaticElement) && automaticElement.ValueKind == JsonValueKind.Array
                ? JsonSerializer.Deserialize<List<string>>(automaticElement.GetRawText()) ?? new()
                : new(),
            TemplateId = ReadString(manifest, "template", ColorPackPalette.ReferenceTemplateId),
            Badges = ReadString(colors, "badges"),
            ActiveButtons = ReadString(colors, "activeButtons"),
            ActiveButtonText = ReadString(colors, "activeButtonText"),
            OutgoingMessages = ReadString(colors, "outgoingMessages"),
            CinematicOverlay = ReadString(colors, "cinematicOverlay"),
            PrimaryAccent = ReadRequiredColor(colors, "primaryAccent"),
            SecondaryAccent = ReadRequiredColor(colors, "secondaryAccent"),
            Focus = ReadRequiredColor(colors, "focus"),
            ActionButtons = ReadRequiredColor(colors, "actionButtons"),
            Progress = ReadRequiredColor(colors, "progress"),
            Background = ReadRequiredColor(colors, "background"),
            Bars = ReadRequiredColor(colors, "bars"),
            Menus = ReadRequiredColor(colors, "menus"),
            MenuHeader = ReadRequiredColor(colors, "menuHeader"),
            Cards = ReadRequiredColor(colors, "cards"),
            Border = ReadRequiredColor(colors, "border"),
            Notifications = ReadRequiredColor(colors, "notifications"),
            PrimaryText = ReadRequiredColor(colors, "primaryText"),
            SecondaryText = ReadRequiredColor(colors, "secondaryText"),
            HighlightText = ReadRequiredColor(colors, "highlightText")
        };
        ColorPackProjectService.Save(projectPath, document);

        return new PackRestoreResult
        {
            Kind = PackArchiveKind.Color,
            ProjectPath = projectPath,
            RestoreDirectory = restoreDirectory
        };
    }

    private static PackRestoreResult RestoreComplete(string zipPath, string restoreDirectory)
    {
        var info = PackArchiveInspectorService.Inspect(zipPath, PackArchiveKind.Complete);
        using var archive = ZipFile.OpenRead(zipPath);
        var packsDirectory = Path.Combine(restoreDirectory, "Packs");
        Directory.CreateDirectory(packsDirectory);
        var projectsDirectory = Path.Combine(restoreDirectory, "Projects");
        Directory.CreateDirectory(projectsDirectory);

        string? visualZip = null;
        string? loginZip = null;
        string? soundZip = null;
        string? colorZip = null;
        var childProjects = new List<string>();

        foreach (var kind in new[] { PackArchiveKind.Visual, PackArchiveKind.Login, PackArchiveKind.Sound, PackArchiveKind.Color })
        {
            var bundleEntryName = PackArchiveInspectorService.GetBundleEntryName(kind);
            var entry = FindEntry(archive, bundleEntryName);
            if (entry is null)
            {
                if (kind is PackArchiveKind.Visual or PackArchiveKind.Login)
                {
                    throw new InvalidDataException(Loc.Format("ServiceGeneratedZipMissingFile", bundleEntryName));
                }

                continue;
            }

            var childZipPath = Path.Combine(packsDirectory, Path.GetFileName(bundleEntryName));
            ExtractEntry(entry, childZipPath);
            var childInfo = PackArchiveInspectorService.Inspect(childZipPath, kind);
            var childDirectory = Path.Combine(projectsDirectory, $"{kind}-{MakeSafeFileName(childInfo.Name)}");
            Directory.CreateDirectory(childDirectory);

            var restoredChild = kind switch
            {
                PackArchiveKind.Visual => RestoreVisual(childZipPath, childDirectory),
                PackArchiveKind.Login => RestoreLogin(childZipPath, childDirectory),
                PackArchiveKind.Sound => RestoreSound(childZipPath, childDirectory),
                PackArchiveKind.Color => RestoreColor(childZipPath, childDirectory),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            childProjects.Add(restoredChild.ProjectPath);

            switch (kind)
            {
                case PackArchiveKind.Visual:
                    visualZip = childZipPath;
                    break;
                case PackArchiveKind.Login:
                    loginZip = childZipPath;
                    break;
                case PackArchiveKind.Sound:
                    soundZip = childZipPath;
                    break;
                case PackArchiveKind.Color:
                    colorZip = childZipPath;
                    break;
            }
        }

        var previewPath = ExtractEmbeddedPreview(archive, restoreDirectory);
        var projectPath = Path.Combine(restoreDirectory, MakeSafeFileName(info.Name) + ".acmp");
        CompletePackProjectService.Save(
            projectPath,
            info.Id,
            info.Name,
            info.Author,
            info.Version,
            info.Description,
            previewPath,
            visualZip,
            loginZip,
            soundZip,
            colorZip);

        return new PackRestoreResult
        {
            Kind = PackArchiveKind.Complete,
            ProjectPath = projectPath,
            RestoreDirectory = restoreDirectory,
            ChildProjectPaths = childProjects
        };
    }

    private static string RestoreFolderName(string zipPath, string packName) =>
        MakeSafeFileName(string.IsNullOrWhiteSpace(packName) ? Path.GetFileNameWithoutExtension(zipPath) : packName) + " - Restored Project";

    private static string CreateUniqueRestoreDirectory(string zipPath, string packName)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(zipPath)) ?? Environment.CurrentDirectory;
        var folderName = RestoreFolderName(zipPath, packName);
        var candidate = Path.Combine(parent, folderName);
        if (!Directory.Exists(candidate) && !File.Exists(candidate))
        {
            return candidate;
        }

        for (var index = 2; index < 1000; index++)
        {
            candidate = Path.Combine(parent, $"{folderName} ({index})");
            if (!Directory.Exists(candidate) && !File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(parent, $"{folderName} - {Guid.NewGuid():N}");
    }

    private static string? ExtractEmbeddedPreview(ZipArchive archive, string destinationDirectory)
    {
        var matches = archive.Entries.Where(entry =>
                string.Equals(entry.FullName, "preview.jpg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.FullName, "preview.png", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count > 1)
        {
            throw new InvalidDataException(Loc.Get("CommunityPreviewMultipleEmbedded"));
        }

        if (matches.Count == 0)
        {
            return null;
        }

        var extension = Path.GetExtension(matches[0].FullName).ToLowerInvariant();
        var destination = Path.Combine(destinationDirectory, "CommunityPreview" + extension);
        ExtractEntry(matches[0], destination);
        CommunityPreviewService.ValidatePreviewFile(destination);
        return destination;
    }

    private static ZipArchiveEntry FindRequiredEntry(ZipArchive archive, string name)
    {
        return FindEntry(archive, name)
            ?? throw new InvalidDataException(Loc.Format("ServiceGeneratedZipMissingFile", name));
    }

    private static ZipArchiveEntry? FindEntry(ZipArchive archive, string name)
    {
        return archive.Entries.SingleOrDefault(entry =>
            string.Equals(entry.FullName.Replace('\\', '/'), name.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
    }

    private static void ExtractEntry(ZipArchiveEntry entry, string destinationPath)
    {
        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var input = entry.Open();
        using var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
    }

    private static JsonElement ReadManifest(ZipArchive archive, string manifestName)
    {
        var entry = FindRequiredEntry(archive, manifestName);
        using var stream = entry.Open();
        using var document = JsonDocument.Parse(stream);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(Loc.Format("ServiceRestoreInvalidManifest", manifestName));
        }
        return document.RootElement.Clone();
    }

    private static string ReadString(JsonElement element, string propertyName, string fallback = "")
    {
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return fallback;
        }

        return property.GetString()?.Trim() ?? fallback;
    }

    private static string ReadRequiredColor(JsonElement colors, string propertyName)
    {
        var value = ReadString(colors, propertyName);
        if (!ColorPackGeneratorService.IsValidMasterColor(value))
        {
            throw new InvalidDataException(Loc.Format("ServiceRestoreInvalidColor", propertyName));
        }
        return ColorPackGeneratorService.NormalizeMasterColor(value);
    }

    private static void WriteSoundProject(string projectPath, SoundPackProjectDocument document)
    {
        var projectDirectory = Path.GetDirectoryName(projectPath) ?? Environment.CurrentDirectory;
        Directory.CreateDirectory(projectDirectory);

        document.CommunityPreviewPath = MakePortablePath(projectDirectory, document.CommunityPreviewPath);
        foreach (var sound in document.Sounds)
        {
            sound.SourcePath = MakePortablePath(projectDirectory, sound.SourcePath);
        }

        File.WriteAllText(projectPath, JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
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

    private static string MakeSafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string((value ?? string.Empty)
            .Select(character => invalid.Contains(character) ? '_' : character)
            .ToArray())
            .Trim()
            .TrimEnd('.');
        return string.IsNullOrWhiteSpace(cleaned) ? "Restored Pack" : cleaned;
    }
}
