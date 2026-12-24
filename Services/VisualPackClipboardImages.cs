using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnikiVisualPackCreator.Services;

internal sealed class VisualPackClipboardImages
{
    private const string ProjectFolderSuffix = ".clipboard-images";
    private static readonly string TemporaryRoot = Path.Combine(Path.GetTempPath(), "AnikiPackCreator", "ClipboardImages");
    private readonly string sessionDirectory = Path.Combine(TemporaryRoot, Guid.NewGuid().ToString("N"));
    private uint lastClipboardSequence;
    private string? lastClipboardPath;

    internal string? Paste()
    {
        var sequence = GetClipboardSequenceNumber();
        if (sequence != 0 && sequence == lastClipboardSequence && File.Exists(lastClipboardPath))
            return lastClipboardPath;

        var data = System.Windows.Clipboard.GetDataObject();
        var image = ReadImage(data);
        if (image is null)
            return null;

        lastClipboardPath = Store(image);
        lastClipboardSequence = sequence == GetClipboardSequenceNumber() ? sequence : 0;
        return lastClipboardPath;
    }

    private static BitmapSource? ReadImage(System.Windows.IDataObject? data)
    {
        // Browsers can supply a PNG with a reliable alpha channel alongside a legacy bitmap.
        if (data?.GetData("PNG", false) is Stream png)
        {
            using (png)
            {
                try
                {
                    if (png.CanSeek) png.Position = 0;
                    return new PngBitmapDecoder(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                }
                catch (FileFormatException) { }
                catch (NotSupportedException) { }
            }
        }

        return data?.GetData(System.Windows.DataFormats.Bitmap) is BitmapSource bitmap
            ? RepairBitmapAlpha(bitmap)
            : null;
    }

    private static BitmapSource RepairBitmapAlpha(BitmapSource bitmap)
    {
        if (bitmap.Format != PixelFormats.Bgra32 && bitmap.Format != PixelFormats.Pbgra32)
            return bitmap;

        // Legacy clipboard bitmaps can have RGB data with an unused, zero-filled alpha byte.
        var stride = checked(bitmap.PixelWidth * 4);
        var pixels = new byte[checked(stride * bitmap.PixelHeight)];
        bitmap.CopyPixels(pixels, stride, 0);
        for (var index = 3; index < pixels.Length; index += 4)
        {
            if (pixels[index] != 0)
                return bitmap;
        }

        return BitmapSource.Create(bitmap.PixelWidth, bitmap.PixelHeight, bitmap.DpiX, bitmap.DpiY,
            PixelFormats.Bgr32, null, pixels, stride);
    }

    internal string Store(BitmapSource image)
    {
        Directory.CreateDirectory(sessionDirectory);
        var path = Path.Combine(sessionDirectory, Guid.NewGuid().ToString("N") + ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Open(path, FileMode.CreateNew);
        encoder.Save(stream);
        return path;
    }

    internal static string? CopyToProject(string projectPath, string? sourcePath)
    {
        if (!IsClipboardImage(sourcePath))
            return sourcePath;

        var projectDirectory = GetProjectFolder(projectPath);
        if (string.Equals(projectDirectory, Path.GetDirectoryName(sourcePath), StringComparison.OrdinalIgnoreCase))
            return sourcePath;

        var destination = Path.Combine(projectDirectory, Path.GetFileName(sourcePath!));
        Directory.CreateDirectory(projectDirectory);
        if (!File.Exists(destination))
            File.Copy(sourcePath!, destination);
        return destination;
    }

    internal static bool IsClipboardImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _) ||
            !string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
            return false;

        var directory = Path.GetDirectoryName(path)!;
        return directory.EndsWith(ProjectFolderSuffix, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(Path.GetDirectoryName(directory), TemporaryRoot, StringComparison.OrdinalIgnoreCase);
    }

    internal void CleanUp()
    {
        try
        {
            if (!Directory.Exists(sessionDirectory))
                return;

            foreach (var path in Directory.EnumerateFiles(sessionDirectory, "*.png"))
                File.Delete(path);
            Directory.Delete(sessionDirectory);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal void Prune(IEnumerable<string?> sourcePaths) => PruneFolder(sessionDirectory, sourcePaths);

    internal static string GetProjectFolder(string projectPath) => Path.GetFullPath(projectPath) + ProjectFolderSuffix;

    internal static void PruneFolder(string folder, IEnumerable<string?> sourcePaths)
    {
        try
        {
            var directory = new DirectoryInfo(folder);
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return;

            var retained = new HashSet<string?>(sourcePaths, StringComparer.OrdinalIgnoreCase);
            foreach (var image in directory.EnumerateFiles("*.png"))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(image.Name), "N", out _) ||
                    retained.Contains(image.FullName))
                    continue;

                try { image.Delete(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetClipboardSequenceNumber();
}
