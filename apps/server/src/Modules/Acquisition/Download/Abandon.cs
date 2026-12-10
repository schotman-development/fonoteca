using Fonoteca.Acquisition.Storage;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

/// <summary>What is left of a download nobody will finish: its files, and the provider's copy.</summary>
internal static class Abandon
{
    public static async Task OfAsync(
        DownloadRow row,
        Providers providers,
        Inbox inbox,
        DownloadStore store,
        CancellationToken cancellationToken)
    {
        inbox.Remove(row.Id);
        if (row.ProviderDownloadId is null || providers.Find(row.ProviderId) is not { } provider)
        {
            return;
        }

        try
        {
            await provider.ForgetAsync(row.ProviderDownloadId, cancellationToken).ConfigureAwait(false);
        }
        catch (ProviderException unreachable)
        {
            await store.NoteAsync(row.Id, $"The provider could not be told to forget it: {unreachable.Message}", cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
