using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnikiVisualPackCreator.Services;

public static class CommunityPreviewService
{
    public const long MaximumPreviewBytes = 20L * 1024L * 1024L;

    internal const int CoverWidth = 1920;
    internal const int CoverHeight = 1080;
    private static readonly Rect CoverBounds = new(0, 0, CoverWidth, CoverHeight);

    internal static BitmapSource RenderSceneCover(FrameworkElement scene)
    {
        scene.UpdateLayout();
        if (scene.ActualWidth <= 0 || scene.ActualHeight <= 0)
            throw new InvalidOperationException(Loc.Get("CommunityCoverSceneUnavailable"));

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawRectangle(new VisualBrush(scene)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, scene.ActualWidth, scene.ActualHeight),
                Stretch = Stretch.Fill
            }, null, CoverBounds);
        return RenderCover(visual);
    }

    internal static BitmapSource ComposeVideoCover(BitmapSource frame, BitmapSource overlay)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(frame, CoverBounds);
            context.DrawImage(overlay, CoverBounds);
        }
        return RenderCover(visual);
    }

    private static BitmapSource RenderCover(DrawingVisual visual)
    {
        var cover = new RenderTargetBitmap(CoverWidth, CoverHeight, 96, 96, PixelFormats.Pbgra32);
        cover.Render(visual);
        cover.Freeze();
        return cover;
    }

    public static string? AddPreviewToArchive(ZipArchive archive, string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return null;
        }

        var extension = ValidatePreviewFile(sourcePath);
        var entryName = "preview" + extension;
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var output = entry.Open();
        input.CopyTo(output);
        return entryName;
    }

    public static string ValidatePreviewFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException(Loc.Get("CommunityPreviewFileMissing"), path);
        }

        var info = new FileInfo(path);
        if (info.Length <= 0 || info.Length > MaximumPreviewBytes)
        {
            throw new InvalidDataException(Loc.Get("CommunityPreviewInvalidSize"));
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> header = stackalloc byte[16];
        var read = stream.Read(header);
        stream.Position = 0;

        string extension;
        if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            extension = ".jpg";
        }
        else if (read >= 8 &&
                 header[0] == 0x89 && header[1] == (byte)'P' && header[2] == (byte)'N' && header[3] == (byte)'G' &&
                 header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            extension = ".png";
        }
        else
        {
            throw new InvalidDataException(Loc.Get("CommunityPreviewInvalidFormat"));
        }

        try
        {
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.FirstOrDefault();
            if (frame is null || frame.PixelWidth <= 0 || frame.PixelHeight <= 0)
            {
                throw new InvalidDataException(Loc.Get("CommunityPreviewInvalidImage"));
            }
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidDataException(Loc.Get("CommunityPreviewInvalidImage"), ex);
        }

        return extension;
    }

    public static BitmapSource? LoadPreviewBitmap(string? path, int decodePixelWidth = 420)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (decodePixelWidth > 0)
            {
                bitmap.DecodePixelWidth = decodePixelWidth;
            }
            bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    public static void ValidateEmbeddedPreview(string zipPath, bool required)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var matches = archive.Entries
            .Where(entry =>
                string.Equals(entry.FullName, "preview.jpg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.FullName, "preview.png", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count > 1)
        {
            throw new InvalidDataException(Loc.Get("CommunityPreviewMultipleEmbedded"));
        }

        if (matches.Count == 0)
        {
            if (required)
            {
                throw new InvalidDataException(Loc.Get("CommunityPreviewRequiredForShare"));
            }
            return;
        }

        var entry = matches[0];
        if (entry.Length <= 0 || entry.Length > MaximumPreviewBytes)
        {
            throw new InvalidDataException(Loc.Get("CommunityPreviewInvalidSize"));
        }

        using var stream = entry.Open();
        Span<byte> header = stackalloc byte[8];
        var read = stream.Read(header);
        var isJpeg = read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
        var isPng = read >= 8 &&
                    header[0] == 0x89 && header[1] == (byte)'P' && header[2] == (byte)'N' && header[3] == (byte)'G' &&
                    header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A;
        if (!isJpeg && !isPng)
        {
            throw new InvalidDataException(Loc.Get("CommunityPreviewInvalidFormat"));
        }
    }
}
