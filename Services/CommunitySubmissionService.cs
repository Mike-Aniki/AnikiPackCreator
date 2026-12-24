using AnikiVisualPackCreator.Localization;
using AnikiVisualPackCreator.Models;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;

namespace AnikiVisualPackCreator.Services;


public sealed class CommunitySubmissionContext
{
    public required string PackId { get; init; }
    public required PackArchiveKind Kind { get; init; }
    public required string PackName { get; init; }
    public required string Author { get; init; }
    public required string Version { get; init; }
    public IReadOnlyList<PackArchiveKind> IncludedKinds { get; init; } = [];
}

public sealed class CommunitySubmissionResult
{
    public required string OutputDirectory { get; init; }
    public required string OriginalFileName { get; init; }
    public bool IsMultipart { get; init; }
    public int PartCount { get; init; }
}

public static class CommunitySubmissionService
{
    // GitHub currently limits ZIP attachments in issues to 25 MB. Keep a safety
    // margin so direct uploads remain comfortably below the platform limit.
    private const long DirectUploadLimitBytes = 23L * 1024 * 1024;
    private const int PartPayloadBytes = 20 * 1024 * 1024;

    public static CommunitySubmissionResult? PrepareAndOpen(
        Window owner,
        CommunitySubmissionContext context,
        string submissionUrl,
        Action<string> exportPack,
        Action<string>? setStatus = null,
        Action<string>? filesReady = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(exportPack);

        var safePackName = MakeSafeFileName(context.PackName);
        var originalFileName = safePackName + ".zip";
        var tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "AnikiPackCreator",
            "CommunityShare",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        var tempPackPath = Path.Combine(tempDirectory, originalFileName);

        try
        {
            setStatus?.Invoke(LocalizationService.Get("StatusCommunityPreparing"));
            exportPack(tempPackPath);

            var fileInfo = new FileInfo(tempPackPath);
            if (!fileInfo.Exists || fileInfo.Length <= 0)
            {
                throw new InvalidOperationException(LocalizationService.Get("CommunityShareGeneratedPackMissing"));
            }

            CommunityPreviewService.ValidateEmbeddedPreview(tempPackPath, required: true);

            var includedKinds = context.IncludedKinds.Count > 0
                ? context.IncludedKinds
                : new[] { context.Kind };
            var contentLines = string.Join(
                Environment.NewLine,
                includedKinds.Distinct().Select(kind => $"✓ {PackValidationService.GetKindDisplayName(kind)}"));
            var summary = LocalizationService.Format(
                "CommunityPublishSummaryMessage",
                context.PackName.Trim(),
                context.Author.Trim(),
                context.Version.Trim(),
                context.PackId.Trim(),
                PackValidationService.GetKindDisplayName(context.Kind),
                contentLines,
                fileInfo.Length / (1024d * 1024d));

            var publishAnswer = CreatorDialog.Show(
                owner,
                summary,
                LocalizationService.Get("CommunityPublishSummaryTitle"),
                MessageBoxButton.OKCancel,
                MessageBoxImage.Information);
            if (publishAnswer != MessageBoxResult.OK)
            {
                setStatus?.Invoke(LocalizationService.Get("StatusCommunityCancelled"));
                return null;
            }

            var needsMultipart = fileInfo.Length > DirectUploadLimitBytes;
            var expectedPartCount = needsMultipart
                ? (int)Math.Ceiling(fileInfo.Length / (double)PartPayloadBytes)
                : 1;

            if (needsMultipart)
            {
                var sizeMb = fileInfo.Length / (1024d * 1024d);
                var answer = CreatorDialog.Show(
                    owner,
                    LocalizationService.Format("CommunityShareLargePackMessage", sizeMb, expectedPartCount),
                    LocalizationService.Get("CommunityShareLargePackTitle"),
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Information);

                if (answer != MessageBoxResult.OK)
                {
                    setStatus?.Invoke(LocalizationService.Get("StatusCommunityCancelled"));
                    return null;
                }
            }

            using var folderDialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = LocalizationService.Get("CommunityShareChooseFolder"),
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true
            };

            if (folderDialog.ShowDialog() != System.Windows.Forms.DialogResult.OK ||
                string.IsNullOrWhiteSpace(folderDialog.SelectedPath))
            {
                setStatus?.Invoke(LocalizationService.Get("StatusCommunityCancelled"));
                return null;
            }

            setStatus?.Invoke(LocalizationService.Get("StatusCommunityPreparingFiles"));
            var selectedFolder = folderDialog.SelectedPath;
            var result = ProcessingWindow.Run<CommunitySubmissionResult>(owner,
                LocalizationService.Get("StatusCommunityPreparingFiles"), _ =>
                {
                    if (needsMultipart)
                    {
                        var outputDirectory = CreateUniqueDirectory(
                            selectedFolder, safePackName + " - Community Upload");
                        var partCount = CreateMultipartFiles(tempPackPath, outputDirectory, safePackName, originalFileName);
                        return new CommunitySubmissionResult
                        {
                            OutputDirectory = outputDirectory,
                            OriginalFileName = originalFileName,
                            IsMultipart = true,
                            PartCount = partCount
                        };
                    }

                    var outputPath = CreateUniqueFilePath(selectedFolder, originalFileName);
                    File.Copy(tempPackPath, outputPath, overwrite: false);
                    return new CommunitySubmissionResult
                    {
                        OutputDirectory = selectedFolder,
                        OriginalFileName = Path.GetFileName(outputPath),
                        IsMultipart = false,
                        PartCount = 1
                    };
                });

            // The project file goes in the folder the user picked, never inside the
            // "Community Upload" folder, so it cannot be attached to the submission by mistake.
            Mouse.OverrideCursor = null;
            filesReady?.Invoke(selectedFolder);

            CreatorDialog.Show(
                owner,
                result.IsMultipart
                    ? LocalizationService.Format("CommunityShareMultipartReadyMessage", result.PartCount, result.OutputDirectory)
                    : LocalizationService.Format("CommunityShareSingleReadyMessage", result.OriginalFileName, result.OutputDirectory),
                LocalizationService.Get("CommunityShareReadyTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            OpenFolder(result.OutputDirectory);
            OpenUrl(submissionUrl);

            setStatus?.Invoke(
                result.IsMultipart
                    ? LocalizationService.Format("StatusCommunityMultipartReady", result.PartCount)
                    : LocalizationService.Get("StatusCommunitySingleReady"));

            return result;
        }
        finally
        {
            Mouse.OverrideCursor = null;
            TryDeleteDirectory(tempDirectory);
        }
    }

    private static int CreateMultipartFiles(
        string sourceZipPath,
        string outputDirectory,
        string safePackName,
        string originalFileName)
    {
        var sourceInfo = new FileInfo(sourceZipPath);
        var totalParts = (int)Math.Ceiling(sourceInfo.Length / (double)PartPayloadBytes);
        var submissionId = Guid.NewGuid().ToString("N");
        var originalSha256 = ComputeSha256(sourceZipPath);

        using var source = File.OpenRead(sourceZipPath);
        var buffer = new byte[PartPayloadBytes];

        for (var partIndex = 1; partIndex <= totalParts; partIndex++)
        {
            var bytesRead = ReadChunk(source, buffer);
            if (bytesRead <= 0)
            {
                throw new EndOfStreamException("The source pack ended before all multipart files were created.");
            }

            var chunk = buffer.AsSpan(0, bytesRead).ToArray();
            var chunkSha256 = Convert.ToHexString(SHA256.HashData(chunk)).ToLowerInvariant();
            var partFileName = $"{safePackName}.part{partIndex:00}-of-{totalParts:00}.zip";
            var partPath = Path.Combine(outputDirectory, partFileName);

            var manifest = new MultipartManifest
            {
                FormatVersion = 1,
                Type = "aniki-community-multipart",
                SubmissionId = submissionId,
                OriginalFileName = originalFileName,
                OriginalSize = sourceInfo.Length,
                OriginalSha256 = originalSha256,
                Part = partIndex,
                TotalParts = totalParts,
                ChunkSize = bytesRead,
                ChunkSha256 = chunkSha256,
                CreatedWith = "Aniki Pack Creator"
            };

            using var archiveStream = File.Create(partPath);
            using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Create);

            var manifestEntry = archive.CreateEntry("multipart.json", CompressionLevel.Optimal);
            using (var manifestStream = manifestEntry.Open())
            using (var writer = new StreamWriter(manifestStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                writer.Write(JsonSerializer.Serialize(manifest, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                }));
            }

            var chunkEntry = archive.CreateEntry("chunk.bin", CompressionLevel.NoCompression);
            using (var chunkStream = chunkEntry.Open())
            {
                chunkStream.Write(chunk, 0, chunk.Length);
            }
        }

        if (source.Position != source.Length)
        {
            throw new InvalidOperationException("The multipart export did not consume the complete source pack.");
        }

        return totalParts;
    }

    private static int ReadChunk(Stream source, byte[] buffer)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = source.Read(buffer, total, buffer.Length - total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string CreateUniqueDirectory(string parentDirectory, string preferredName)
    {
        var candidate = Path.Combine(parentDirectory, preferredName);
        if (!Directory.Exists(candidate) && !File.Exists(candidate))
        {
            Directory.CreateDirectory(candidate);
            return candidate;
        }

        for (var index = 2; ; index++)
        {
            candidate = Path.Combine(parentDirectory, $"{preferredName} ({index})");
            if (!Directory.Exists(candidate) && !File.Exists(candidate))
            {
                Directory.CreateDirectory(candidate);
                return candidate;
            }
        }
    }

    private static string CreateUniqueFilePath(string directory, string preferredFileName)
    {
        var candidate = Path.Combine(directory, preferredFileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            return candidate;
        }

        var stem = Path.GetFileNameWithoutExtension(preferredFileName);
        var extension = Path.GetExtension(preferredFileName);
        for (var index = 2; ; index++)
        {
            candidate = Path.Combine(directory, $"{stem} ({index}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    private static string MakeSafeFileName(string value)
    {
        var result = string.IsNullOrWhiteSpace(value) ? "AnikiPack" : value.Trim();
        foreach (var character in Path.GetInvalidFileNameChars())
        {
            result = result.Replace(character, '_');
        }

        return string.IsNullOrWhiteSpace(result) ? "AnikiPack" : result;
    }

    private static void OpenFolder(string directory)
    {
        Process.Start(new ProcessStartInfo(directory)
        {
            UseShellExecute = true
        });
    }

    private static void OpenUrl(string url)
    {
        Process.Start(new ProcessStartInfo(url)
        {
            UseShellExecute = true
        });
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
            // Temporary cleanup must never block the sharing flow.
        }
    }

    private sealed class MultipartManifest
    {
        public int FormatVersion { get; init; }
        public required string Type { get; init; }
        public required string SubmissionId { get; init; }
        public required string OriginalFileName { get; init; }
        public long OriginalSize { get; init; }
        public required string OriginalSha256 { get; init; }
        public int Part { get; init; }
        public int TotalParts { get; init; }
        public int ChunkSize { get; init; }
        public required string ChunkSha256 { get; init; }
        public required string CreatedWith { get; init; }
    }
}
