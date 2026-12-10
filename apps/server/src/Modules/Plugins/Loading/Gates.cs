using Fonoteca.Sdk;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Plugins.Loading;

/// <summary>
/// A plugin's download provider as the server sees it: silent while the plugin is disabled, and a
/// plugin's own failure, whatever it is, reported as a provider's.
/// </summary>
internal sealed class GatedDownloadProvider(string pluginId, string pluginName, PluginState state, IDownloadProvider inner) : IDownloadProvider
{
    private const string Disabled = "The plugin is disabled";

    public async Task<ProviderInfo> GetInfoAsync(CancellationToken cancellationToken) =>
        !state.IsEnabled
            ? new ProviderInfo(pluginId, pluginName, "", false, Configured: false, CanDownload: false, Disabled)
            : await GuardAsync(() => inner.GetInfoAsync(cancellationToken)).ConfigureAwait(false);

    public Task<IReadOnlyList<OfferedAlbumSummary>> SearchAsync(string query, int limit, CancellationToken cancellationToken) =>
        GuardAsync(() => inner.SearchAsync(query, limit, cancellationToken));

    public Task<OfferedAlbum?> FindAlbumAsync(string albumId, CancellationToken cancellationToken) =>
        GuardAsync(() => inner.FindAlbumAsync(albumId, cancellationToken));

    public Task<string> StartAsync(string albumId, IReadOnlyList<string>? trackIds, CancellationToken cancellationToken) =>
        GuardAsync(() => inner.StartAsync(albumId, trackIds, cancellationToken));

    public Task<PreparationStatus> GetStatusAsync(string downloadId, CancellationToken cancellationToken) =>
        GuardAsync(() => inner.GetStatusAsync(downloadId, cancellationToken));

    public Task<long> FetchTrackAsync(string downloadId, string trackId, string destination, CancellationToken cancellationToken) =>
        GuardAsync(() => inner.FetchTrackAsync(downloadId, trackId, destination, cancellationToken));

    public Task ForgetAsync(string downloadId, CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            await inner.ForgetAsync(downloadId, cancellationToken).ConfigureAwait(false);
            return true;
        });

    private async Task<T> GuardAsync<T>(Func<Task<T>> call)
    {
        if (!state.IsEnabled)
        {
            throw new ProviderException(Disabled);
        }

        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (Exception failed) when (failed is not (ProviderException or OperationCanceledException))
        {
            throw new ProviderException($"The plugin '{pluginId}' failed: {failed.GetType().Name}: {Messages.Shown(failed.Message)}", inner: failed);
        }
    }
}

/// <summary>A plugin's data source: nothing to say while the plugin is disabled, and unavailable where it fails.</summary>
internal sealed class GatedFactSource(string pluginId, PluginState state, IFactSource inner) : IFactSource
{
    public Task<FactAnswer?> AskAboutArtistAsync(Guid musicBrainzArtistId, CancellationToken cancellationToken) =>
        GuardAsync(() => inner.AskAboutArtistAsync(musicBrainzArtistId, cancellationToken));

    public Task<FactAnswer?> AskAboutAlbumAsync(Guid musicBrainzReleaseId, CancellationToken cancellationToken) =>
        GuardAsync(() => inner.AskAboutAlbumAsync(musicBrainzReleaseId, cancellationToken));

    private async Task<FactAnswer?> GuardAsync(Func<Task<FactAnswer?>> call)
    {
        if (!state.IsEnabled)
        {
            return null;
        }

        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (Exception failed) when (failed is not (FactSourceUnavailableException or OperationCanceledException))
        {
            throw new FactSourceUnavailableException($"The plugin '{pluginId}' failed: {failed.GetType().Name}: {Messages.Shown(failed.Message)}", failed);
        }
    }
}

internal static class Messages
{
    private const int Longest = 300;

    /// <summary>A plugin's words as shown to an administrator: one line, cut short.</summary>
    public static string Shown(string message)
    {
        var line = string.Concat(message.Where(character => !char.IsControl(character)));
        return line.Length > Longest ? line[..Longest] : line;
    }
}
