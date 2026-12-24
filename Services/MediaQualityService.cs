using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Windows.Media.Imaging;

namespace AnikiVisualPackCreator.Services;

public static class MediaQualityService
{
    private const long LargeImageBytes = 20L * 1024 * 1024;
    private const long LargeWaveBytes = 20L * 1024 * 1024;
    private const long LargeMp3Bytes = 50L * 1024 * 1024;
    private const long LargeVideoBytes = 500L * 1024 * 1024;

    public static IReadOnlyList<string> GetImageWarnings(string path, int minimumWidth = 1280, int minimumHeight = 720)
    {
        var warnings = new List<string>();
        try
        {
            var info = new FileInfo(path);
            if (info.Exists && info.Length > LargeImageBytes)
            {
                warnings.Add(Loc.Format("MediaWarningLargeImage", FormatBytes(info.Length)));
            }

            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            if (frame.PixelWidth < minimumWidth || frame.PixelHeight < minimumHeight)
            {
                warnings.Add(Loc.Format(
                    "MediaWarningLowResolutionImage",
                    frame.PixelWidth,
                    frame.PixelHeight,
                    minimumWidth,
                    minimumHeight));
            }
        }
        catch
        {
            // Import validation reports unreadable files separately. Quality checks are advisory only.
        }

        return warnings;
    }

    public static IReadOnlyList<string> GetAudioWarnings(SoundPackSoundState sound)
    {
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(sound.SourcePath) || !File.Exists(sound.SourcePath))
        {
            return warnings;
        }

        var info = new FileInfo(sound.SourcePath);
        if (sound.IsMusic)
        {
            if (info.Length > LargeMp3Bytes)
            {
                warnings.Add(Loc.Format("MediaWarningLargeAudio", FormatBytes(info.Length)));
            }

            return warnings;
        }

        if (info.Length > LargeWaveBytes)
        {
            warnings.Add(Loc.Format("MediaWarningLargeAudio", FormatBytes(info.Length)));
        }

        var analysis = SoundPackAudioNormalizationService.AnalyzeWaveFile(sound.SourcePath);
        if (analysis.IsSupported && analysis.IsEffectivelySilent)
        {
            warnings.Add(Loc.Get("MediaWarningSilentAudio"));
        }
        else if (analysis.IsSupported && analysis.ActiveRmsDb < -50)
        {
            warnings.Add(Loc.Format("MediaWarningVeryQuietAudio", analysis.ActiveRmsDb));
        }

        return warnings;
    }

    public static IReadOnlyList<string> GetVideoWarnings(LoginPackMediaInfo info)
    {
        var warnings = new List<string>();
        if (info.Width > 0 && info.Height > 0 && ((long)info.Width * info.Height < 1280L * 720L))
        {
            warnings.Add(Loc.Format("MediaWarningLowResolutionVideo", info.Width, info.Height));
        }

        if (info.FileSizeBytes > LargeVideoBytes)
        {
            warnings.Add(Loc.Format("MediaWarningLargeVideo", FormatBytes(info.FileSizeBytes)));
        }

        return warnings;
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
        {
            return $"{bytes / (1024d * 1024d * 1024d):0.0} {(AnikiVisualPackCreator.Localization.LocalizationService.ActiveLanguage == "fr" ? "Go" : "GB")}";
        }

        return $"{bytes / (1024d * 1024d):0.0} {(AnikiVisualPackCreator.Localization.LocalizationService.ActiveLanguage == "fr" ? "Mo" : "MB")}";
    }
}
