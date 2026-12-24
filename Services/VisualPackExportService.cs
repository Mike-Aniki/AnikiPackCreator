using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace AnikiVisualPackCreator.Services;

public static class VisualPackExportService
{
    internal static void WriteImage(VisualPackAssetState asset, Stream destination)
    {
        if (asset.IsFinalAsset && Math.Abs(asset.Zoom - 1.0) < 0.0001 &&
            Math.Abs(asset.PanX) < 0.0001 && Math.Abs(asset.PanY) < 0.0001 && !asset.FlipHorizontal)
        {
            using var original = new FileStream(asset.SourcePath!, FileMode.Open, FileAccess.Read, FileShare.Read);
            original.CopyTo(destination);
            return;
        }

        var source = ImageRenderService.LoadBitmap(asset.SourcePath!);
        var output = ImageRenderService.Render(source, asset.Definition.Width, asset.Definition.Height, asset);
        ImageRenderService.EncodeJpeg(output, destination);
    }

    public static void Export(
        string destinationZipPath,
        string packId,
        string packName,
        string author,
        string version,
        string description,
        string? communityPreviewPath,
        IReadOnlyCollection<VisualPackAssetState> assets,
        Action<int, string>? progress = null)
    {
        PackValidationService.EnsureExportCommon(
            PackArchiveKind.Visual, packId, packName, author, version, description, communityPreviewPath);
        var missing = assets.Where(asset => !asset.IsReady && !asset.Definition.Optional).Select(asset => asset.FileName).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(Loc.Format("ServiceMissingSourceImages", string.Join("\n", missing)));
        }

        if (string.IsNullOrWhiteSpace(packName))
        {
            throw new InvalidOperationException(Loc.Get("ServicePackNameRequired"));
        }

        if (string.IsNullOrWhiteSpace(packId))
        {
            throw new InvalidOperationException(Loc.Get("ServicePackIdRequired"));
        }

        if (string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidOperationException(Loc.Get("ServicePackVersionRequired"));
        }

        var destinationDirectory = Path.GetDirectoryName(destinationZipPath);
        if (!string.IsNullOrWhiteSpace(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        var temporaryZipPath = destinationZipPath + ".tmp-" + Guid.NewGuid().ToString("N");

        try
        {
            using (var file = new FileStream(temporaryZipPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                var index = 0;
                foreach (var asset in assets.Where(asset => asset.IsReady))
                {
                    index++;
                    progress?.Invoke(index, asset.DisplayName);

                    var entry = archive.CreateEntry(asset.FileName, CompressionLevel.Optimal);
                    using var entryStream = entry.Open();
                    WriteImage(asset, entryStream);
                }

                CommunityPreviewService.AddPreviewToArchive(archive, communityPreviewPath);

                var creatorVersion = typeof(VisualPackExportService).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
                var manifestEntry = archive.CreateEntry("visualpack.json", CompressionLevel.Optimal);
                using var manifestStream = manifestEntry.Open();
                JsonSerializer.Serialize(manifestStream, new
                {
                    formatVersion = 1,
                    id = packId.Trim(),
                    name = packName.Trim(),
                    author = author?.Trim() ?? string.Empty,
                    version = version.Trim(),
                    description = description?.Trim() ?? string.Empty,
                    builtInSeed = false,
                    createdWith = "Aniki Pack Creator",
                    creatorVersion
                }, new JsonSerializerOptions { WriteIndented = true });
            }

            ProcessingWindow.ReportFinalizing();
            ValidateGeneratedZip(temporaryZipPath);
            ProcessingWindow.CheckCancellation();
            File.Move(temporaryZipPath, destinationZipPath, true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryZipPath))
                {
                    File.Delete(temporaryZipPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void ValidateGeneratedZip(string zipPath)
    {
        using var archive = ZipFile.OpenRead(zipPath);

        foreach (var definition in VisualPackAssetDefinition.All)
        {
            var entry = archive.Entries.SingleOrDefault(item =>
                string.Equals(item.FullName, definition.FileName, StringComparison.OrdinalIgnoreCase));

            if (entry is null && definition.Optional) continue;
            if (entry is null)
            {
                throw new InvalidDataException(Loc.Format("ServiceGeneratedZipMissingFile", definition.FileName));
            }

            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            buffer.Position = 0;
            var decoder = BitmapDecoder.Create(
                buffer,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];

            if (!definition.AcceptsSize(frame.PixelWidth, frame.PixelHeight))
            {
                throw new InvalidDataException(Loc.Format(
                    "ServiceGeneratedInvalidDimensions",
                    definition.FileName,
                    frame.PixelWidth,
                    frame.PixelHeight,
                    definition.Width,
                    definition.Height));
            }
        }

        var manifestEntry = archive.Entries.SingleOrDefault(item =>
            string.Equals(item.FullName, "visualpack.json", StringComparison.OrdinalIgnoreCase));
        if (manifestEntry is null)
        {
            throw new InvalidDataException(Loc.Format("ServiceGeneratedZipMissingFile", "visualpack.json"));
        }

        using var manifestStream = manifestEntry.Open();
        using var manifestDocument = JsonDocument.Parse(manifestStream);
        var root = manifestDocument.RootElement;
        if (!root.TryGetProperty("id", out var id) || string.IsNullOrWhiteSpace(id.GetString()) ||
            !root.TryGetProperty("version", out var version) || string.IsNullOrWhiteSpace(version.GetString()))
        {
            throw new InvalidDataException(Loc.Get("ServiceGeneratedManifestInvalid"));
        }
    }
}
