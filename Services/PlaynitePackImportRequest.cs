using AnikiVisualPackCreator.Models;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Services;

internal sealed class PlaynitePackImportRequest : IDisposable
{
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnikiPackCreator", "PlayniteImports");
    private readonly string id = Guid.NewGuid().ToString("N");
    private readonly string directory;
    private bool sent;

    internal PlaynitePackImportRequest()
    {
        directory = Path.Combine(Root, id);
        Directory.CreateDirectory(directory);
    }

    internal string ZipPath => Path.Combine(directory, "pack.zip");
    private string ReadyPath => Path.Combine(directory, "ready");
    private string ClaimedPath => Path.Combine(directory, "claimed");
    private string ResultPath => Path.Combine(directory, "result.json");

    internal static bool TryGetLaunchTarget(System.Windows.Window owner, out string? executable)
    {
        executable = PlayniteInstallation.ReadOverride() ?? PlayniteInstallation.Detect();
        if (PlayniteInstallation.IsExecutable(executable)) return true;

        var picker = new OpenFileDialog
        {
            Title = Loc.Get("PlayniteImportChooseExecutable"),
            Filter = Loc.Get("PlayniteImportExecutableFilter"),
            FileName = PlayniteInstallation.ExecutableName
        };
        if (picker.ShowDialog(owner) != true) return false;
        executable = picker.FileName;
        if (!PlayniteInstallation.IsExecutable(executable))
            throw new InvalidDataException(Loc.Get("PlayniteImportInvalidExecutable"));

        PlayniteInstallation.SaveOverride(executable);
        return true;
    }

    internal async Task SendAsync(string? executable, PackArchiveKind kind)
    {
        File.WriteAllText(ReadyPath, string.Empty);
        var uri = $"playnite://anikicreator/import/{id}";
        if (kind != PackArchiveKind.Complete)
            uri += "/" + kind.ToString().ToLowerInvariant();
        var launch = executable is null
            ? new ProcessStartInfo(uri) { UseShellExecute = true }
            : new ProcessStartInfo(executable) { WorkingDirectory = Path.GetDirectoryName(executable)! };
        if (executable is not null)
        {
            launch.ArgumentList.Add("--uridata");
            launch.ArgumentList.Add(uri);
        }

        using var process = Process.Start(launch);
        sent = true;
        var clock = Stopwatch.StartNew();
        while (true)
        {
            if (File.Exists(ResultPath))
            {
                var result = JsonSerializer.Deserialize<ImportResult>(File.ReadAllText(ResultPath));
                if (result?.Imported != true)
                    throw new InvalidDataException(result?.Error ?? Loc.Get("PlayniteImportFailed"));
                return;
            }

            if (clock.Elapsed >= TimeSpan.FromSeconds(60) && !File.Exists(ClaimedPath))
                throw new TimeoutException(Loc.Get("PlayniteImportNoResponse"));
            if (clock.Elapsed >= TimeSpan.FromMinutes(10))
                throw new TimeoutException(Loc.Get("PlayniteImportStillRunning"));

            await Task.Delay(250);
        }
    }

    public void Dispose()
    {
        try
        {
            if (sent && !File.Exists(ResultPath))
            {
                // Claim the still-pending marker before removing files the Helper might be reading.
                File.Move(ReadyPath, Path.Combine(directory, "cancelled"));
            }

            foreach (var file in Directory.EnumerateFiles(directory))
                File.Delete(file);
            Directory.Delete(directory);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed record ImportResult(bool Imported, string? Error);
}
