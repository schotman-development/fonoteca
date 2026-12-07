using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.ListenBrainz;

internal sealed class ListenBrainzImporter(
    IDbContextFactory<ListeningDbContext> database,
    PasswordVault vault,
    ListenBrainzClient client,
    IListenedTracks tracks,
    IHearts hearts) : IListenBrainzImport
{
    /// <summary>ListenBrainz asks for no more than one request a second.</summary>
    private static readonly TimeSpan BetweenRequests = TimeSpan.FromSeconds(1);

    public async Task<ListenBrainzImportResult?> ImportAsync(Account account, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var link = await context.ListenBrainzLinks
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.AccountId == account.Id, cancellationToken)
            .ConfigureAwait(false);
        if (link is null)
        {
            return null;
        }

        var token = vault.Open(ListenBrainzLinkStore.PurposeOf(account.Id), link.Token);
        var (listensRead, playsAdded) = await ImportListensAsync(account, link.ListenBrainzUser, token, cancellationToken)
            .ConfigureAwait(false);
        var (lovesRead, lovesMatched) = await ImportLovesAsync(account, link.ListenBrainzUser, token, cancellationToken)
            .ConfigureAwait(false);
        return new(listensRead, playsAdded, lovesRead, lovesMatched);
    }

    private async Task<(int Read, int Added)> ImportListensAsync(
        Account account,
        string user,
        string token,
        CancellationToken cancellationToken)
    {
        int read = 0, added = 0;
        DateTimeOffset? before = null;
        while (true)
        {
            var page = await client.GetListensAsync(user, token, before, cancellationToken).ConfigureAwait(false);
            read += page.Read;
            added += await AddPlaysAsync(account, page.Items, cancellationToken).ConfigureAwait(false);
            if (page.IsLast || page.Next is null)
            {
                return (read, added);
            }

            // A whole page in one second would be asked for again for ever: past it, that second is passed over.
            before = before is { } asked && page.Next >= asked ? page.Next.Value.AddSeconds(-1) : page.Next;
            await Task.Delay(BetweenRequests, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<int> AddPlaysAsync(
        Account account,
        IReadOnlyList<(DateTimeOffset At, string RecordingId)> listens,
        CancellationToken cancellationToken)
    {
        if (listens.Count == 0)
        {
            return 0;
        }

        var songs = await tracks
            .FindSongsAsync(listens.Select(listen => listen.RecordingId).Distinct().ToList(), cancellationToken)
            .ConfigureAwait(false);
        var held = listens.Where(listen => songs.ContainsKey(listen.RecordingId.ToLowerInvariant())).ToList();
        if (held.Count == 0)
        {
            return 0;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songIds = held.Select(listen => songs[listen.RecordingId.ToLowerInvariant()].SongId).Distinct().ToArray();
        var earliest = held.Min(listen => listen.At);
        var latest = held.Max(listen => listen.At).AddSeconds(1);
        var kept = (await context.Plays
                .Where(play => play.AccountId == account.Id
                    && songIds.Contains(play.SongId)
                    && play.At >= earliest
                    && play.At < latest)
                .Select(play => new { play.SongId, play.At })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .Select(play => (play.SongId, play.At.ToUnixTimeSeconds()))
            .ToHashSet();

        var added = 0;
        foreach (var listen in held)
        {
            var song = songs[listen.RecordingId.ToLowerInvariant()];
            if (!kept.Add((song.SongId, listen.At.ToUnixTimeSeconds())))
            {
                continue;
            }

            context.Plays.Add(new PlayRow
            {
                AccountId = account.Id,
                SongId = song.SongId,
                AlbumId = song.AlbumId,
                At = listen.At,
                IsImported = true,
            });
            added++;
        }

        await AccountGone.IgnoreAsync(() => context.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
        return added;
    }

    private async Task<(int Read, int Matched)> ImportLovesAsync(
        Account account,
        string user,
        string token,
        CancellationToken cancellationToken)
    {
        var recordings = new List<string>();
        var read = 0;
        while (true)
        {
            var page = await client.GetLovedAsync(user, token, read, cancellationToken).ConfigureAwait(false);
            recordings.AddRange(page.Items);
            read += page.Read;
            if (page.IsLast)
            {
                break;
            }

            await Task.Delay(BetweenRequests, cancellationToken).ConfigureAwait(false);
        }

        var songs = await tracks.FindSongsAsync(recordings.Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var songIds = songs.Values.Select(song => song.SongId).Distinct().ToList();
        if (songIds.Count > 0)
        {
            await hearts.AddAsync(account, songIds, cancellationToken).ConfigureAwait(false);
        }

        return (read, songs.Count);
    }
}
