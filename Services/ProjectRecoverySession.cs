using System.Diagnostics;
using System.Text.Json;

namespace AnikiVisualPackCreator.Services;

internal sealed class ProjectRecoverySession
{
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AnikiPackCreator", "RefonteTest", "Recovery");
    private static readonly string[] Extensions = [".avpc", ".aspc", ".acpc", ".alpc", ".acmp"];
    private static readonly string[] ClipboardExtensions = [".avpc", ".acpc", ".alpc", ".acmp"];

    private readonly string directory;
    private readonly FileStream sessionLock;

    private ProjectRecoverySession(string directory)
    {
        this.directory = directory;
        sessionLock = new FileStream(Path.Combine(directory, "session.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    internal static ProjectRecoverySession? OpenAbandoned()
    {
        if (!Directory.Exists(Root)) return null;

        foreach (var candidate in new DirectoryInfo(Root).EnumerateDirectories()
                     .Where(d => Guid.TryParseExact(d.Name, "N", out _) &&
                                 !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                     .OrderByDescending(d => Extensions.Max(ext => File.GetLastWriteTimeUtc(DraftPath(d.FullName, ext)))))
        {
            if (!Extensions.Any(ext => File.Exists(DraftPath(candidate.FullName, ext)))) continue;

            try
            {
                var session = new ProjectRecoverySession(candidate.FullName);
                if (session.GetDrafts().Length > 0) return session;
                session.sessionLock.Dispose();
            }
            catch (IOException)
            {
                // Another Creator instance may still own this session.
            }
        }

        return null;
    }

    internal static ProjectRecoverySession Start()
    {
        var directory = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return new ProjectRecoverySession(directory);
    }

    internal string[] GetDrafts() =>
        Extensions.Select(ext => DraftPath(directory, ext)).Where(File.Exists).ToArray();

    internal bool Save(string extension, Action<string> writeProject)
    {
        var path = DraftPath(directory, extension);
        // Keep relative paths valid and leave the last good draft in place until the write succeeds.
        var pending = path + ".pending";
        return TryFileOperation(() =>
        {
            writeProject(pending);
            File.Move(pending, path, overwrite: true);
        });
    }

    internal void Clear(string extension) => TryFileOperation(() => File.Delete(DraftPath(directory, extension)));

    internal static bool SupportsClipboardImages(string extension) => ClipboardExtensions.Contains(extension);

    internal void PruneClipboardImages(IEnumerable<string?> openSources)
    {
        var visualPath = DraftPath(directory, ".avpc");
        var completePath = DraftPath(directory, ".acmp");
        var colorPath = DraftPath(directory, ".acpc");
        var loginPath = DraftPath(directory, ".alpc");
        var folders = ClipboardExtensions
            .Select(extension => VisualPackClipboardImages.GetProjectFolder(DraftPath(directory, extension) + ".pending"))
            .Where(Directory.Exists).ToArray();
        if (folders.Length == 0) return;

        try
        {
            var retained = openSources.ToList();
            if (File.Exists(visualPath))
            {
                var visual = VisualPackProjectService.Load(visualPath);
                retained.Add(visual.CommunityPreviewPath);
                retained.AddRange(visual.Assets.Select(asset => asset.SourcePath));
            }
            if (File.Exists(completePath))
            {
                var complete = CompletePackProjectService.Load(completePath);
                retained.Add(complete.CommunityPreviewPath);
                foreach (var draft in complete.Drafts)
                {
                    retained.Add(draft.PreviewPath);
                    retained.AddRange(draft.Assets.Select(asset => asset.SourcePath));
                }
            }

            if (File.Exists(colorPath)) retained.Add(ColorPackProjectService.Load(colorPath).CommunityPreviewPath);
            if (File.Exists(loginPath)) retained.Add(LoginPackProjectService.Load(loginPath).CommunityPreviewPath);
            foreach (var folder in folders) VisualPackClipboardImages.PruneFolder(folder, retained);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            // Keep the images if the references in a recovery file could not be verified.
            Trace.TraceWarning(exception.Message);
        }
    }

    internal void Release() => sessionLock.Dispose();

    internal void Finish()
    {
        // Release project sources only when the session is explicitly closed or discarded.
        foreach (var extension in Extensions)
        {
            Clear(extension);
            var pending = DraftPath(directory, extension) + ".pending";
            TryFileOperation(() => File.Delete(pending));
            var sidecar = new DirectoryInfo(VisualPackClipboardImages.GetProjectFolder(pending));
            TryFileOperation(() =>
            {
                if (!sidecar.Exists || sidecar.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
                foreach (var image in sidecar.EnumerateFiles("*.png")) image.Delete();
                sidecar.Delete();
            });
        }

        Release();
        TryFileOperation(() =>
        {
            File.Delete(Path.Combine(directory, "session.lock"));
            Directory.Delete(directory);
        });
    }

    private static string DraftPath(string directory, string extension) => Path.Combine(directory, "Draft" + extension);

    private static bool TryFileOperation(Action operation)
    {
        try
        {
            operation();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(exception.Message);
            return false;
        }
    }
}
