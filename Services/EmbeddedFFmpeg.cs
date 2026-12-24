using System.IO.Compression;

namespace AnikiVisualPackCreator.Services;

internal static class EmbeddedFFmpeg
{
    private static readonly Lazy<string> executable = new(Extract);
    internal static string Executable => executable.Value;

    private static string Extract()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"AnikiFFmpeg-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "ffmpeg.exe");
            using (var source = typeof(EmbeddedFFmpeg).Assembly.GetManifestResourceStream("AnikiPackCreator.FFmpeg.exe.gz")
                ?? throw new InvalidOperationException("Embedded FFmpeg is missing."))
            using (var compressed = new GZipStream(source, CompressionMode.Decompress))
            using (var destination = File.Open(path, FileMode.CreateNew))
                compressed.CopyTo(destination);

            AppDomain.CurrentDomain.ProcessExit += (_, _) => Cleanup(directory);
            return path;
        }
        catch
        {
            Cleanup(directory);
            throw;
        }
    }

    private static void Cleanup(string directory)
    {
        try { Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
