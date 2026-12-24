using System.Diagnostics;
using System.Globalization;
using System.Windows.Media.Imaging;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Services;

internal static class LoginCoverFrameService
{
    internal static async Task<BitmapSource> ReadFrameAsync(string path, TimeSpan position)
    {
        var info = new ProcessStartInfo(EmbeddedFFmpeg.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        var size = $"{CommunityPreviewService.CoverWidth}:{CommunityPreviewService.CoverHeight}";
        var filter = $"scale={size}:force_original_aspect_ratio=increase:reset_sar=1,crop={size}";
        string[] arguments =
        [
            "-hide_banner", "-loglevel", "error", "-nostdin", "-ss",
            position.TotalSeconds.ToString("0.######", CultureInfo.InvariantCulture), "-i", path,
            "-map", "0:V:0", "-frames:v", "1", "-vf", filter,
            "-c:v", "png", "-threads", "1", "-f", "image2pipe", "pipe:1"
        ];
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var process = Process.Start(info) ?? throw new InvalidOperationException(Loc.Get("CommunityCoverFrameUnavailable"));
        using var killOnTimeout = timeout.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        using var output = new MemoryStream();
        var errorTask = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(output, timeout.Token),
                process.WaitForExitAsync(timeout.Token), errorTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw new IOException(Loc.Get("CommunityCoverFrameUnavailable"));
        }

        if (process.ExitCode != 0 || output.Length == 0)
            throw new IOException(Loc.Get("CommunityCoverFrameUnavailable") + Environment.NewLine + errorTask.Result.Trim());

        output.Position = 0;
        var frame = new PngBitmapDecoder(output, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        frame.Freeze();
        return frame;
    }
}
