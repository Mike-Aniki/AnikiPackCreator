using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace AnikiVisualPackCreator.Services;

public static class MusicNormalizationService
{
    private const double TargetLoudness = -28.0;
    private const double Tolerance = 0.5;
    private const double PeakCeiling = -1.5;

    public static string CreateNormalizedCopy(string sourcePath)
    {
        var ffmpeg = FindFFmpeg();
        var outputPath = Path.Combine(Path.GetTempPath(), $"AnikiMusic-{Guid.NewGuid():N}.mp3");

        try
        {
            var source = Measure(ffmpeg, sourcePath);
            if (source.Peak <= PeakCeiling &&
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

    private static string FindFFmpeg()
    {
        foreach (var path in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Tools", "ffmpeg.exe"),
            Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe")
        })
        {
            if (File.Exists(path)) return path;
        }

        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var path = Path.Combine(directory.Trim('"'), "ffmpeg.exe");
            if (File.Exists(path)) return path;
        }

        throw new FileNotFoundException("FFmpeg is required for music normalization. Place ffmpeg.exe in Tools next to AnikiPackCreator.exe.");
    }

    private static string Run(string executable, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "-hide_banner", "-nostdin", "-nostats", "-loglevel", "info" }.Concat(arguments))
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Unable to start FFmpeg.");
        var read = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(300_000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException("FFmpeg audio processing timed out.");
        }
        var log = read.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            throw new InvalidDataException($"FFmpeg audio processing failed (exit code {process.ExitCode}).\n{log}");
        }
        return log;
    }
}
