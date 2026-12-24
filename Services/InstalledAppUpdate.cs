using Velopack;
using Velopack.Sources;

namespace AnikiVisualPackCreator.Services;

internal sealed class InstalledAppUpdate
{
    private readonly UpdateManager manager = new(new GithubSource(AppUpdateService.RepositoryUrl, null, false));

    internal bool IsInstalled => manager.IsInstalled;
    internal VelopackAsset? Pending => manager.UpdatePendingRestart;

    internal Task<UpdateInfo?> CheckAsync() => manager.CheckForUpdatesAsync();

    internal Task DownloadAsync(UpdateInfo update, CancellationToken cancellationToken) =>
        manager.DownloadUpdatesAsync(update, cancelToken: cancellationToken);

    internal void ApplyOnExit(VelopackAsset update) =>
        manager.WaitExitThenApplyUpdates(update, silent: false, restart: true);
}
