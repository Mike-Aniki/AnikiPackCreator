using Microsoft.Win32;

namespace AnikiVisualPackCreator.Services;

internal static class PlayniteInstallation
{
    internal const string ExecutableName = "Playnite.DesktopApp.exe";
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AnikiPackCreator", "PlayniteImports", "PlayniteExecutable.txt");

    internal static string? ReadOverride()
    {
        return File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath).Trim() : null;
    }

    internal static void SaveOverride(string? executable)
    {
        if (executable is null)
        {
            File.Delete(SettingsPath);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, executable);
    }

    internal static bool IsExecutable(string? path) =>
        string.Equals(Path.GetFileName(path), ExecutableName, StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    internal static string? Detect()
    {
        using var protocol = Registry.ClassesRoot.OpenSubKey(@"playnite\shell\open\command");
        if (protocol?.GetValue(null) is string command)
        {
            var executableEnd = command.IndexOf(ExecutableName, StringComparison.OrdinalIgnoreCase);
            if (executableEnd >= 0)
            {
                var registered = Environment.ExpandEnvironmentVariables(
                    command[..(executableEnd + ExecutableName.Length)].Trim().TrimStart('"'));
                if (IsExecutable(registered)) return registered;
            }
        }

        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        ];
        return roots.Where(root => !string.IsNullOrEmpty(root))
            .Select(root => Path.Combine(root, "Playnite", ExecutableName))
            .FirstOrDefault(IsExecutable);
    }
}
