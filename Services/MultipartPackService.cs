using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Services;

/// <summary>
/// Rebuilds a pack that CommunitySubmissionService split into several
/// "multipart" ZIPs (multipart.json + chunk.bin) so it can be restored again.
/// </summary>
internal static class MultipartPackService
{
    private const string MultipartType = "aniki-community-multipart";
    private const int MaxParts = 100;
    private static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "AnikiPackCreator", "MultipartRestore");

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Returns the path of the rebuilt ZIP in a temporary folder when <paramref name="zipPath"/>
    /// is one part of a split pack, or null for a normal pack ZIP. Delete it with <see cref="DeleteTemporary"/>.
    /// </summary>
    internal static string? TryReassemble(string zipPath)
    {
        var selected = TryReadManifest(zipPath);
        if (selected is null) return null;

        CleanupStaleFolders();

        var directory = Path.GetDirectoryName(Path.GetFullPath(zipPath))!;
        var parts = new Dictionary<int, (string Path, Manifest Manifest)>();
        foreach (var candidate in Directory.EnumerateFiles(directory, "*.zip"))
        {
            var manifest = TryReadManifest(candidate);
            if (manifest is null || !string.Equals(manifest.SubmissionId, selected.SubmissionId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (manifest.TotalParts != selected.TotalParts || manifest.Part < 1 || manifest.Part > selected.TotalParts)
                throw new InvalidDataException(Loc.Format("MultipartRestoreInvalidPart", Path.GetFileName(candidate)));
            if (parts.TryGetValue(manifest.Part, out var duplicate))
                throw new InvalidDataException(Loc.Format("MultipartRestoreDuplicatePart", manifest.Part,
                    Path.GetFileName(duplicate.Path), Path.GetFileName(candidate)));
            parts[manifest.Part] = (candidate, manifest);
        }

        var missing = Enumerable.Range(1, selected.TotalParts).Where(part => !parts.ContainsKey(part)).ToArray();
        if (missing.Length > 0)
            throw new FileNotFoundException(Loc.Format("MultipartRestoreMissingParts",
                string.Join(", ", missing.Select(part => $"{part}/{selected.TotalParts}")), directory));

        var folder = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var outputPath = Path.Combine(folder, SafeFileName(selected.OriginalFileName));
        try
        {
            using (var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                for (var index = 1; index <= selected.TotalParts; index++)
                {
                    ProcessingWindow.CheckCancellation();
                    var (path, manifest) = parts[index];
                    using var archive = ZipFile.OpenRead(path);
                    var chunk = FindEntry(archive, "chunk.bin")!;
                    using var input = chunk.Open();
                    using var buffer = new MemoryStream();
                    input.CopyTo(buffer);
                    var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
                    if (bytes.Length != manifest.ChunkSize
                        || !HashMatches(SHA256.HashData(bytes), manifest.ChunkSha256))
                        throw new InvalidDataException(Loc.Format("MultipartRestoreCorruptPart", Path.GetFileName(path)));
                    output.Write(bytes);
                }
            }

            var info = new FileInfo(outputPath);
            if ((selected.OriginalSize > 0 && info.Length != selected.OriginalSize)
                || (!string.IsNullOrWhiteSpace(selected.OriginalSha256) && !HashMatches(ComputeSha256(outputPath), selected.OriginalSha256)))
                throw new InvalidDataException(Loc.Get("MultipartRestoreRebuiltMismatch"));

            return outputPath;
        }
        catch
        {
            DeleteTemporary(outputPath);
            throw;
        }
    }

    /// <summary>Deletes the temporary folder created by <see cref="TryReassemble"/>.</summary>
    internal static void DeleteTemporary(string? rebuiltZipPath)
    {
        if (string.IsNullOrWhiteSpace(rebuiltZipPath)) return;
        try
        {
            var folder = Path.GetDirectoryName(rebuiltZipPath);
            if (folder is not null && Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch
        {
            // Cleanup must never block a restore; stale folders are removed on the next run.
        }
    }

    private static Manifest? TryReadManifest(string zipPath)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            if (archive.Entries.Count != 2) return null;
            var manifestEntry = FindEntry(archive, "multipart.json");
            if (manifestEntry is null || FindEntry(archive, "chunk.bin") is null) return null;
            using var stream = manifestEntry.Open();
            var manifest = JsonSerializer.Deserialize<Manifest>(stream, JsonOptions);
            if (manifest is null || manifest.FormatVersion != 1
                || !string.Equals(manifest.Type?.Trim(), MultipartType, StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(manifest.SubmissionId)
                || manifest.TotalParts < 2 || manifest.TotalParts > MaxParts
                || manifest.Part < 1 || manifest.Part > manifest.TotalParts
                || manifest.ChunkSize <= 0 || string.IsNullOrWhiteSpace(manifest.ChunkSha256))
                return null;
            return manifest;
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static ZipArchiveEntry? FindEntry(ZipArchive archive, string name) =>
        archive.Entries.FirstOrDefault(entry => string.Equals(entry.FullName, name, StringComparison.OrdinalIgnoreCase));

    private static bool HashMatches(byte[] hash, string? expected) =>
        string.Equals(Convert.ToHexString(hash), expected?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static byte[] ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }

    private static string SafeFileName(string? value)
    {
        var name = Path.GetFileName(value ?? string.Empty);
        foreach (var character in Path.GetInvalidFileNameChars()) name = name.Replace(character, '_');
        if (string.IsNullOrWhiteSpace(name)) name = "RestoredPack";
        return name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? name : name + ".zip";
    }

    private static void CleanupStaleFolders()
    {
        try
        {
            if (!Directory.Exists(TempRoot)) return;
            foreach (var folder in Directory.EnumerateDirectories(TempRoot))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddHours(-1))
                        Directory.Delete(folder, recursive: true);
                }
                catch
                {
                    // Folder may still be in use by another Creator instance.
                }
            }
        }
        catch
        {
        }
    }

    private sealed class Manifest
    {
        public int FormatVersion { get; set; }
        public string? Type { get; set; }
        public string? SubmissionId { get; set; }
        public string? OriginalFileName { get; set; }
        public long OriginalSize { get; set; }
        public string? OriginalSha256 { get; set; }
        public int Part { get; set; }
        public int TotalParts { get; set; }
        public int ChunkSize { get; set; }
        public string? ChunkSha256 { get; set; }
    }
}
