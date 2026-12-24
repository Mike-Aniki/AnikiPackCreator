using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AnikiVisualPackCreator.Models;

public sealed class CompletePackDraft
{
    public PackArchiveKind Kind { get; set; }
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? PreviewPath { get; set; }
    public List<VisualPackAssetProjectState> Assets { get; set; } = [];
    public List<SoundPackSoundProjectState> Sounds { get; set; } = [];
    public string? VideoPath { get; set; }
    public ColorPackPalette? Palette { get; set; }

    private VisualPackAssetState[] VisualAssets() => VisualPackAssetDefinition.All.Select(definition =>
    {
        var saved = Assets.FirstOrDefault(a => string.Equals(a.FileName, definition.FileName, StringComparison.OrdinalIgnoreCase));
        return new VisualPackAssetState(definition) { SourcePath = saved?.SourcePath, IsFinalAsset = saved?.IsFinalAsset ?? false,
            FlipHorizontal = saved?.FlipHorizontal ?? false, Zoom = saved?.Zoom ?? 1, PanX = saved?.PanX ?? 0, PanY = saved?.PanY ?? 0 };
    }).ToArray();

    private SoundPackSoundState[] AudioSounds() => SoundPackSoundDefinition.All.Append(SoundPackSoundDefinition.LegacyWarning)
        .Select(definition => new SoundPackSoundState(definition) { SourcePath = Sounds.FirstOrDefault(s => s.Key == definition.Key)?.SourcePath }).ToArray();

    public List<string> ContentErrors()
    {
        var errors = new List<string>();
        switch (Kind)
        {
            case PackArchiveKind.Visual:
                foreach (var asset in VisualAssets().Where(a => !a.IsReady && (!a.Definition.Optional || !string.IsNullOrWhiteSpace(a.SourcePath))))
                    errors.Add(Loc.Format("CompleteDraftMissingAsset", asset.DisplayName));
                break;
            case PackArchiveKind.Sound:
                var sounds = AudioSounds();
                if (!sounds.Any(s => s.IsReady)) errors.Add(Loc.Get("SoundValidationAtLeastOne"));
                foreach (var sound in sounds.Where(s => !s.IsReady && !string.IsNullOrWhiteSpace(s.SourcePath)))
                    errors.Add(Loc.Format("CompleteDraftMissingAsset", sound.DisplayName));
                break;
            case PackArchiveKind.Login:
                if (string.IsNullOrWhiteSpace(VideoPath) || !File.Exists(VideoPath)) errors.Add(Loc.Get("LoginValidationSelectVideo"));
                else try { LoginPackExportService.ValidateVideoFile(VideoPath); } catch (Exception ex) { errors.Add(ex.Message); }
                break;
            case PackArchiveKind.Color:
                try { ColorPackGeneratorService.ValidatePalette(Palette ?? throw new InvalidDataException(Loc.Get("ColorValidationIncompleteTitle"))); }
                catch (Exception ex) { errors.Add(ex.Message); }
                break;
            default: throw new InvalidDataException();
        }
        return errors;
    }

    public List<string> Errors() => ContentErrors().Concat(PackValidationService.ValidateCommon(Kind, Id, Name, Author, Version,
        Description, PreviewPath, PackValidationOperation.Export).Errors).Distinct().ToList();

    internal void WriteThemePreview(string folder)
    {
        var errors = ContentErrors();
        if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
        switch (Kind)
        {
            case PackArchiveKind.Visual:
                foreach (var asset in VisualAssets().Where(asset => asset.IsReady))
                {
                    ProcessingWindow.CheckCancellation();
                    using var output = File.Create(Path.Combine(folder, asset.FileName));
                    VisualPackExportService.WriteImage(asset, output);
                }
                break;
            case PackArchiveKind.Sound:
                foreach (var sound in AudioSounds().Where(sound => sound.IsReady))
                {
                    ProcessingWindow.CheckCancellation();
                    using var output = File.Create(Path.Combine(folder, Path.GetFileName(sound.TargetPath)));
                    SoundPackExportService.WriteAudio(sound, output);
                }
                break;
            case PackArchiveKind.Login:
                File.Copy(VideoPath!, Path.Combine(folder, "Login.mp4"));
                break;
            case PackArchiveKind.Color:
                File.WriteAllText(Path.Combine(folder, "colors.xaml"), ColorPackGeneratorService.Generate(Palette!));
                break;
        }
    }

    internal PackArchiveInfo Export(string path, Action<string> report)
    {
        var errors = Errors();
        if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
        ProcessingWindow.CheckCancellation();
        report(Loc.Format("CompleteDraftGenerating", Name));
        switch (Kind)
        {
            case PackArchiveKind.Visual:
                var assets = VisualAssets();
                VisualPackExportService.Export(path, Id, Name, Author, Version, Description, PreviewPath, assets,
                    (step, asset) => ProcessingWindow.ReportItem(report, asset, step, assets.Count(a => a.IsReady)));
                break;
            case PackArchiveKind.Sound:
                var sounds = AudioSounds();
                SoundPackExportService.Export(path, Id, Name, Author, Version, Description, PreviewPath, sounds,
                    (step, sound) => ProcessingWindow.ReportItem(report, sound, step, sounds.Count(s => s.IsReady)));
                break;
            case PackArchiveKind.Login:
                LoginPackExportService.Export(path, Id, Name, Author, Version, Description, PreviewPath, VideoPath!,
                    (step, asset) => ProcessingWindow.ReportItem(report, asset, step, 1));
                break;
            case PackArchiveKind.Color:
                ColorPackExportService.Export(path, Id, Name, Author, Version, Description, PreviewPath, Palette!);
                break;
        }
        return PackArchiveInspectorService.ValidateForComplete(path, Kind);
    }

    internal string ToEditorJson()
    {
        var doc = Kind == PackArchiveKind.Color ? JsonSerializer.SerializeToNode(Palette)!.AsObject() : new JsonObject();
        doc["FormatVersion"] = 1;
        doc["PackId"] = Id;
        doc["PackName"] = Name;
        doc["Author"] = Author;
        doc["Version"] = Version;
        doc["Description"] = Description;
        doc["CommunityPreviewPath"] = PreviewPath;
        switch (Kind)
        {
            case PackArchiveKind.Visual: doc["Assets"] = JsonSerializer.SerializeToNode(Assets); break;
            case PackArchiveKind.Sound: doc["Sounds"] = JsonSerializer.SerializeToNode(Sounds); break;
            case PackArchiveKind.Login: doc["VideoSourcePath"] = VideoPath; break;
            case PackArchiveKind.Color: doc["TemplateId"] = ColorPackPalette.ReferenceTemplateId; break;
        }
        return doc.ToJsonString();
    }
}
