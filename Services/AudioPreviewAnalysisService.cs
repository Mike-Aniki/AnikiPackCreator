using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AnikiVisualPackCreator.Services;

internal static class AudioPreviewAnalysisService
{
    private static Process Start(string path, params string[] arguments)
    {
        var info = new ProcessStartInfo(EmbeddedFFmpeg.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "-hide_banner", "-nostdin", "-i", path }) info.ArgumentList.Add(argument);
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new InvalidOperationException("FFmpeg could not start.");
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    internal static async Task<TimeSpan?> ReadDurationAsync(string path, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var process = Start(path, "-map", "0:a:0", "-t", "0", "-f", "null", "-");
        using var registration = cancellation.Register(() => Kill(process));
        var errorTask = process.StandardError.ReadToEndAsync();
        var outputTask = process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync(cancellation);
        await outputTask;
        var error = await errorTask;
        var match = Regex.Match(error, @"Duration:\s*(\d+:\d+:\d+(?:\.\d+)?)");
        return match.Success && TimeSpan.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var duration) ? duration : null;
    }

    internal static async Task<byte[]> RenderWaveformAsync(string path, CancellationToken cancellation)
    {
        var image = await RenderWaveformAtRateAsync(path, 4000, cancellation);
        if (image.Length != 0) return image;
        return await RenderWaveformAtRateAsync(path, 48000, cancellation);
    }

    private static async Task<byte[]> RenderWaveformAtRateAsync(string path, int sampleRate, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var padding = sampleRate == 48000 ? ",apad=whole_len=560" : string.Empty;
        var filter = $"[0:a:0]aformat=channel_layouts=mono,aresample={sampleRate}{padding},showwavespic=s=560x160:colors=0xF4C46B:scale=log[wave]";
        using var process = Start(path, "-filter_complex", filter,
            "-map", "[wave]", "-frames:v", "1", "-c:v", "png", "-threads", "1", "-f", "image2pipe", "pipe:1");
        using var registration = cancellation.Register(() => Kill(process));
        var errorTask = process.StandardError.ReadToEndAsync();
        using var output = new MemoryStream();
        try
        {
            await process.StandardOutput.BaseStream.CopyToAsync(output, cancellation);
            await process.WaitForExitAsync(cancellation);
            await errorTask;
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await process.WaitForExitAsync();
            throw;
        }
        return process.ExitCode == 0 ? output.ToArray() : Array.Empty<byte>();
    }
}
