using System.Diagnostics;
using System.Globalization;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Services;

internal static class LoginVideoAdaptationService
{
    private const string ScaleFilter = "scale=w='min(iw,1920)':h='min(ih,1080)':force_original_aspect_ratio=decrease:force_divisible_by=2:reset_sar=1,setsar=1";

    internal static bool TryEncode(string source, string destination, TimeSpan start, TimeSpan duration,
        Action<string> report, double? framesPerSecond = null)
    {
        var elapsed = Stopwatch.StartNew();
        var keyframeRate = (int)Math.Round(Math.Clamp(framesPerSecond ?? 30, 1, 1000));
        var settings = FormattableString.Invariant(
            $"keyint={keyframeRate * 10}:min-keyint={keyframeRate}:ref=4:vbv-maxrate=20000:vbv-bufsize=25000");
        var (initialQuality, estimate) = EstimateInitialQuality(source, destination + ".sample", start, duration,
            elapsed, report, settings);
        for (var quality = initialQuality; quality <= 24; quality++)
        {
            var firstAttempt = quality == initialQuality;
            var status = firstAttempt && estimate is { } estimatedBytes
                ? Loc.Format("LoginAdaptEncodingWithEstimate", quality, Mp4InspectorService.FormatBytes(estimatedBytes))
                : Loc.Format(firstAttempt ? "LoginAdaptEncoding" : "LoginAdaptRetryEncoding", quality);
            report(status);
            ProcessingWindow.ReportTimedProgress(null, elapsed.Elapsed, null, FormatWrittenSize(0));
            var completed = Run(destination, duration, elapsed,
            [
                .. EncoderOptions(source, start, duration, quality, settings),
                "-flush_packets", "1", "-movflags", "+faststart", destination
            ]);
            if (!completed || new FileInfo(destination).Length >= Mp4InspectorService.MaxFileSizeBytes)
            {
                File.Delete(destination);
                continue;
            }

            _ = Mp4InspectorService.Inspect(destination);
            ProcessingWindow.ReportTimedProgress(1, elapsed.Elapsed, TimeSpan.Zero, FormatWrittenSize(new FileInfo(destination).Length));
            return true;
        }

        return false;
    }

    private static (int Quality, long? Estimate) EstimateInitialQuality(string source, string sampleFile,
        TimeSpan start, TimeSpan duration, Stopwatch elapsed, Action<string> report, string settings)
    {
        var clipLength = TimeSpan.FromSeconds(3);
        if (duration < TimeSpan.FromSeconds(30)) return (22, null);

        var quality = 22;
        try
        {
            double[] positions = [0.15, 0.50, 0.85];
            for (; quality < 24; quality++)
            {
                var estimates = new List<long>();
                foreach (var position in positions)
                {
                    var offset = TimeSpan.FromSeconds((duration - clipLength).TotalSeconds * position);
                    report(Loc.Format("LoginAdaptSampling", quality, estimates.Count + 1, positions.Length));
                    ProcessingWindow.ReportTimedProgress(null, elapsed.Elapsed, null);
                    if (!Run(sampleFile, clipLength, elapsed,
                        [
                            .. EncoderOptions(source, start + offset, clipLength, quality, settings),
                            "-flags", "+global_header", "-f", "framecrc", sampleFile
                        ], sampling: true))
                        return (quality, null);

                    if (EstimateFromSample(sampleFile, clipLength, duration) is not { } estimate)
                        return (quality, null);
                    estimates.Add(estimate);
                }

                // The median keeps a single unusually calm or busy segment from deciding the RF.
                estimates.Sort();
                var median = estimates[estimates.Count / 2];
                if (median < Mp4InspectorService.MaxFileSizeBytes)
                    return (quality, median);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            Trace.TraceWarning(exception.Message);
        }
        finally
        {
            DeleteTemporaryFile(sampleFile);
        }

        return (quality, null);
    }

    private static long? EstimateFromSample(string path, TimeSpan sampleLength, TimeSpan fullLength)
    {
        long bytes = 0;
        var packetCount = 0;
        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var fields = line.Split(',');
            if (fields.Length < 6 ||
                !long.TryParse(fields[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var packetBytes))
                return null;

            // Short clips force an extra keyframe. Exclude it to avoid skipping a viable RF.
            if (++packetCount > 1) bytes += packetBytes;
        }

        return packetCount > 1 && bytes > 0
            ? (long)(bytes * fullLength.TotalSeconds / sampleLength.TotalSeconds)
            : null;
    }

    private static string[] EncoderOptions(string source, TimeSpan start, TimeSpan duration, int quality,
        string settings) =>
    [
        "-ss", Seconds(start), "-i", source, "-t", Seconds(duration),
        "-map", "0:V:0", "-an", "-sn", "-dn", "-map_metadata", "-1", "-vf", ScaleFilter,
        "-c:v", "libx264", "-preset", "veryslow", "-profile:v", "main", "-pix_fmt", "yuv420p",
        "-fps_mode", "vfr", "-crf", quality.ToString(CultureInfo.InvariantCulture), "-x264-params", settings
    ];

    internal static void DeleteTemporaryFile(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.#######", CultureInfo.InvariantCulture);

    private static bool Run(string destination, TimeSpan duration, Stopwatch elapsed, string[] arguments, bool sampling = false)
    {
        ProcessingWindow.CheckCancellation();
        var info = new ProcessStartInfo(EmbeddedFFmpeg.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "-hide_banner", "-loglevel", "error", "-nostdin", "-nostats",
                     "-stats_period", "0.25", "-progress", "pipe:1", "-y", "-xerror" }.Concat(arguments))
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info) ?? throw new InvalidOperationException(Loc.Get("ErrorLoginAdaptation"));
        using var cancellation = ProcessingWindow.CurrentCancellation.Register(() => StopProcess(process));
        var error = process.StandardError.ReadToEndAsync();
        var exceededSizeLimit = ReadProgress(process.StandardOutput, new FileInfo(destination), duration, elapsed, sampling);
        if (exceededSizeLimit) StopProcess(process);

        process.WaitForExit();
        var details = error.GetAwaiter().GetResult().Trim();
        ProcessingWindow.CheckCancellation();
        if (exceededSizeLimit) return false;
        if (process.ExitCode != 0)
            throw new InvalidDataException(details);
        return true;
    }

    private static void StopProcess(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
    }

    private static bool ReadProgress(StreamReader reader, FileInfo output, TimeSpan duration, Stopwatch elapsed, bool sampling)
    {
        const string timeKey = "out_time_us=";
        const string sizeKey = "total_size=";
        var attempt = Stopwatch.StartNew();
        var next = reader.ReadLineAsync();
        var encodedSeconds = 0d;
        var writtenBytes = 0L;
        var lastSizeCheck = TimeSpan.Zero;
        var lastUpdate = TimeSpan.Zero;

        while (true)
        {
            ProcessingWindow.CheckCancellation();
            if (next.Wait(250))
            {
                var line = next.GetAwaiter().GetResult();
                if (line is null) return false;
                if (line.StartsWith(sizeKey, StringComparison.Ordinal) &&
                    long.TryParse(line.AsSpan(sizeKey.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes))
                {
                    writtenBytes = Math.Max(writtenBytes, bytes);
                    if (writtenBytes >= Mp4InspectorService.MaxFileSizeBytes) return true;
                }
                if (line.StartsWith(timeKey, StringComparison.Ordinal) &&
                    long.TryParse(line.AsSpan(timeKey.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var microseconds))
                    encodedSeconds = Math.Max(encodedSeconds, microseconds / 1_000_000d);
                next = reader.ReadLineAsync();
            }

            var elapsedAttempt = attempt.Elapsed;
            if (elapsedAttempt - lastSizeCheck >= TimeSpan.FromMilliseconds(250))
            {
                lastSizeCheck = elapsedAttempt;
                output.Refresh();
                if (output.Exists) writtenBytes = Math.Max(writtenBytes, output.Length);
                if (writtenBytes >= Mp4InspectorService.MaxFileSizeBytes) return true;
            }

            if (elapsedAttempt - lastUpdate < TimeSpan.FromMilliseconds(500)) continue;
            lastUpdate = elapsedAttempt;
            var fraction = Math.Clamp(encodedSeconds / duration.TotalSeconds, 0, 0.99);
            var remainingSeconds = elapsedAttempt.TotalSeconds * (1 - fraction) / fraction;
            var remaining = elapsedAttempt.TotalSeconds >= 3 && encodedSeconds >= 0.5 &&
                            remainingSeconds < TimeSpan.MaxValue.TotalSeconds
                ? TimeSpan.FromSeconds(remainingSeconds)
                : (TimeSpan?)null;
            ProcessingWindow.ReportTimedProgress(fraction > 0 ? fraction : null, elapsed.Elapsed, remaining,
                sampling ? null : FormatWrittenSize(writtenBytes));
        }
    }

    private static string FormatWrittenSize(long bytes)
    {
        const double bytesPerMegabyte = 1024 * 1024;
        // Round down so an unfinished file below the limit never displays as 50.0 MB.
        return Loc.Format("LoginAdaptWrittenSize", Math.Floor(bytes * 10 / bytesPerMegabyte) / 10,
            Mp4InspectorService.MaxFileSizeBytes / bytesPerMegabyte);
    }
}
