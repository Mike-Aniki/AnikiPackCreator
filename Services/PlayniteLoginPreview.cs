using System.Diagnostics;
using System.Windows;
using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Services;

internal static class PlayniteLoginPreview
{
    private const string SessionVariable = "ANIKI_CREATOR_LOGIN_PREVIEW";
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnikiPackCreator", "LoginPreviews");
    private static readonly string PackRoot = Path.Combine(Path.GetDirectoryName(Root)!, "ThemePreviews");
    private static bool startingPackTest;

    internal static Task StartAsync(string desktopExecutable, string videoPath) =>
        StartAsync(desktopExecutable, PackArchiveKind.Login,
            directory => Task.Run(() => File.Copy(videoPath, Path.Combine(directory, "Login.mp4"))));

    internal static async Task TestPackAsync(Window owner, PackArchiveKind kind, Action<string> prepare, Action<string> setStatus)
    {
        if (startingPackTest) return;
        startingPackTest = true;
        try
        {
            if (!PlaynitePackImportRequest.TryGetLaunchTarget(owner, out var executable)) return;
            setStatus(Loc.Get("PackThemeTestStarting"));
            await StartAsync(executable!, kind, directory =>
            {
                prepare(directory);
                return Task.CompletedTask;
            });
            setStatus(Loc.Get("PackThemeTestPlaying"));
        }
        catch (OperationCanceledException)
        {
            setStatus(Loc.Get("ProcessingCancelled"));
        }
        catch (Exception exception)
        {
            setStatus(string.Empty);
            if (owner.IsLoaded)
                CreatorDialog.Show(owner, exception.Message, Loc.Get("LoginThemeTestAction"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            startingPackTest = false;
        }
    }

    private static async Task StartAsync(string desktopExecutable, PackArchiveKind kind, Func<string, Task> prepare)
    {
        var executable = Path.Combine(Path.GetDirectoryName(desktopExecutable)!, "Playnite.FullscreenApp.exe");
        if (!File.Exists(executable)) throw new FileNotFoundException(Loc.Get("LoginThemeTestFullscreenMissing"));
        if (IsPlayniteRunning("Playnite.DesktopApp") || IsPlayniteRunning("Playnite.FullscreenApp"))
            throw new InvalidOperationException(Loc.Get("LoginThemeTestClosePlaynite"));

        var isLogin = kind == PackArchiveKind.Login;
        var root = isLogin ? Root : PackRoot;
        RemoveAbandonedSessions(root);
        var id = Guid.NewGuid().ToString("N");
        var directory = Directory.CreateDirectory(Path.Combine(root, id)).FullName;
        var result = Path.Combine(directory, "result.txt");
        Process? process = null;
        try
        {
            await prepare(directory);
            var start = new ProcessStartInfo(executable) { WorkingDirectory = Path.GetDirectoryName(executable)! };
            if (isLogin) start.Environment[SessionVariable] = id;
            else start.Environment["ANIKI_CREATOR_PACK_PREVIEW"] = $"{kind.ToString().ToLowerInvariant()}:{id}";
            process = Process.Start(start) ?? throw new InvalidOperationException(Loc.Get("LoginThemeTestNoResponse"));
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(60))
            {
                if (File.Exists(result))
                {
                    var state = File.ReadAllText(result);
                    if (state == "playing") return;
                    throw new InvalidOperationException(Loc.Get(isLogin ? "LoginThemeTestUnavailable" : "PackThemeTestUnavailable"));
                }

                if (process.HasExited) break;
                await Task.Delay(250);
            }

            throw new InvalidOperationException(Loc.Get("LoginThemeTestNoResponse"));
        }
        finally
        {
            if (process is null) RemoveSession(directory);
            else _ = RemoveAfterExitAsync(process, directory);
        }
    }

    private static bool IsPlayniteRunning(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var process in processes) process.Dispose();
        return processes.Length > 0;
    }

    private static async Task RemoveAfterExitAsync(Process process, string directory)
    {
        using (process)
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            RemoveSession(directory);
        }
    }

    private static void RemoveSession(string directory)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file);
            Directory.Delete(directory);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void RemoveAbandonedSessions(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var directory in new DirectoryInfo(root).EnumerateDirectories())
            {
                if (Guid.TryParseExact(directory.Name, "N", out _) &&
                    !directory.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                    directory.LastWriteTimeUtc < cutoff)
                {
                    RemoveSession(directory.FullName);
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
