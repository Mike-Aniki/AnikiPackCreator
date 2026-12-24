using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace AnikiVisualPackCreator.Services;

public static class AudioProcessingService
{
    private const double TargetLoudness = -28.0;
    private const double Tolerance = 0.5;
    private const double PeakCeiling = -1.5;

    private static string CreateNormalizedMusic(string sourcePath)
    {
        var ffmpeg = EmbeddedFFmpeg.Executable;
        var outputPath = Path.Combine(Path.GetTempPath(), $"AnikiMusic-{Guid.NewGuid():N}.mp3");

        try
        {
            var source = Measure(ffmpeg, sourcePath);
            if (Path.GetExtension(sourcePath).Equals(".mp3", StringComparison.OrdinalIgnoreCase) && source.Peak <= PeakCeiling &&
                (double.IsNegativeInfinity(source.Loudness) || Math.Abs(source.Loudness - TargetLoudness) <= Tolerance))
            {
                File.Copy(sourcePath, outputPath);
                return outputPath;
            }

            // Gain constant, limité par le true peak.
            var requestedGain = double.IsNegativeInfinity(source.Loudness) ? 0.0 : TargetLoudness - source.Loudness;
            var gain = Math.Min(requestedGain, PeakCeiling - source.Peak - 0.3);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                Run(ffmpeg, "-y", "-i", sourcePath, "-map", "0:a:0", "-vn",
                    "-af", $"volume={gain.ToString("F4", CultureInfo.InvariantCulture)}dB",
                    "-c:a", "libmp3lame", "-q:a", "0", outputPath);

                var output = Measure(ffmpeg, outputPath);
                if (output.Peak <= PeakCeiling)
                {
                    return outputPath;
                }

                // Marge après encodage MP3.
                gain -= output.Peak - PeakCeiling + 0.3;
            }

            throw new InvalidDataException("Unable to keep the normalized music below the true-peak ceiling.");
        }
        catch
        {
            DeleteTemporaryFile(outputPath);
            throw;
        }
    }

    public static bool IsSupportedSource(string path) =>
        new[] { ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac" }
            .Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static void ValidateSource(string path)
    {
        if (!File.Exists(path) || !IsSupportedSource(path))
            throw new InvalidDataException("Missing or unsupported audio file.");
        Run(EmbeddedFFmpeg.Executable, "-i", path, "-map", "0:a:0",
            "-vn", "-t", "0.2", "-f", "null", "-");
    }

    public static string CreateNormalizedCopy(string sourcePath, string targetPath)
    {
        return targetPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)
            ? CreateNormalizedMusic(sourcePath)
            : CreateNormalizedEffect(sourcePath, targetPath);
    }

    private static string CreateNormalizedEffect(string sourcePath, string targetPath)
    {
        var ffmpeg = EmbeddedFFmpeg.Executable;
        var decoded = Path.Combine(Path.GetTempPath(), $"AnikiAudio-{Guid.NewGuid():N}.wav");
        var output = Path.Combine(Path.GetTempPath(), $"AnikiEffect-{Guid.NewGuid():N}.wav");
        try
        {
            var args = new List<string> { "-y", "-i", sourcePath, "-map", "0:a:0", "-vn" };
            var name = Path.GetFileName(targetPath.Replace('\\', '/'));
            if (name.Equals("navigation.wav", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("activation.wav", StringComparison.OrdinalIgnoreCase))
                args.AddRange(new[] { "-ac", "1", "-ar", "44100" });
            args.AddRange(new[] { "-c:a", "pcm_f32le", decoded });
            Run(ffmpeg, args.ToArray());

            // RMS actif : même seuil que le moteur historique.
            var stats = SoundPackAudioNormalizationService.AnalyzeWaveFile(decoded);
            if (!stats.IsSupported)
                throw new InvalidDataException("Unable to analyze decoded sound effect.");
            var gain = double.IsFinite(stats.ActiveRmsDb) && double.IsFinite(stats.PeakDb)
                ? Math.Min(-28.684 - stats.ActiveRmsDb, -1.0 - stats.PeakDb)
                : 0.0;
            if (Math.Abs(gain) < 0.05) gain = 0;
            Run(ffmpeg, "-y", "-i", decoded, "-map", "0:a:0", "-vn",
                "-af", $"volume={gain.ToString("F6", CultureInfo.InvariantCulture)}dB",
                "-c:a", "pcm_s16le", output);
            return output;
        }
        catch
        {
            DeleteTemporaryFile(output);
            throw;
        }
        finally { DeleteTemporaryFile(decoded); }
    }

    public static void DeleteTemporaryFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static (double Loudness, double Peak) Measure(string ffmpeg, string path)
    {
        var log = Run(ffmpeg, "-i", path, "-map", "0:a:0", "-vn", "-af",
            "loudnorm=I=-28:TP=-1.5:LRA=50:print_format=json", "-f", "null", "-");
        var start = log.LastIndexOf('{');
        var end = log.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            throw new InvalidDataException("FFmpeg did not return a loudness measurement.");
        }

        using var json = JsonDocument.Parse(log.Substring(start, end - start + 1));
        var loudness = ReadNumber(json.RootElement, "input_i");
        var peak = ReadNumber(json.RootElement, "input_tp");
        if ((!double.IsFinite(loudness) && !double.IsNegativeInfinity(loudness)) ||
            (!double.IsFinite(peak) && !double.IsNegativeInfinity(peak)) ||
            (double.IsNegativeInfinity(peak) && double.IsFinite(loudness)))
        {
            throw new InvalidDataException("Invalid audio loudness measurement.");
        }
        return (loudness, peak);
    }

    private static double ReadNumber(JsonElement root, string key)
    {
        var value = root.GetProperty(key).GetString();
        return value == "-inf" ? double.NegativeInfinity :
            double.Parse(value!, CultureInfo.InvariantCulture);
    }

    private static string Run(string executable, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "-hide_banner", "-nostdin", "-nostats", "-loglevel", "info", "-xerror" }.Concat(arguments))
        {
            info.ArgumentList.Add(argument);
        }

        ProcessingWindow.CheckCancellation();
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Unable to start FFmpeg.");
        using var cancellation = ProcessingWindow.CurrentCancellation.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        var read = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(300_000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException("FFmpeg audio processing timed out.");
        }
        var log = read.GetAwaiter().GetResult();
        ProcessingWindow.CheckCancellation();
        if (process.ExitCode != 0)
        {
            throw new InvalidDataException($"FFmpeg audio processing failed (exit code {process.ExitCode}).\n{log}");
        }
        return log;
    }
}
