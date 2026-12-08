using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.ListenBrainz;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Listening.Plays;

internal sealed class PlayStore(
    IDbContextFactory<ListeningDbContext> database,
    PlayingBoard playing,
    ListenBrainzSignal listenBrainz,
    TimeProvider time) : IPlayHistory
{
    public async Task<IReadOnlyList<string>> GetMostPlayedAlbumsAsync(
        Account account,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await AlbumTallies(context, account)
            .OrderByDescending(album => album.Count)
            .ThenByDescending(album => album.LastAt)
            .ThenBy(album => album.Id)
            .Select(album => album.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> GetRecentlyPlayedAlbumsAsync(
        Account account,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await AlbumTallies(context, account)
            .OrderByDescending(album => album.LastAt)
            .ThenBy(album => album.Id)
            .Select(album => album.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, PlayTally>> GetTalliesAsync(
        Account account,
        CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = await context.Plays
            .Where(play => play.AccountId == account.Id)
            .GroupBy(play => play.SongId)
            .Select(song => new Tally { Id = song.Key, Count = song.LongCount(), LastAt = song.Max(play => play.At) })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var albums = await AlbumTallies(context, account).ToListAsync(cancellationToken).ConfigureAwait(false);
        return songs.Concat(albums).ToDictionary(tally => tally.Id, tally => new PlayTally(tally.Count, tally.LastAt));
    }

    public async Task RecordAsync(Account account, IReadOnlyList<Play> plays, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.Plays.AddRange(plays.Select(play => new PlayRow
        {
            AccountId = account.Id,
            SongId = play.SongId,
            AlbumId = play.AlbumId,
            At = play.At,
            IsWaitingToBeSent = true,
        }));
        await AccountGone.IgnoreAsync(() => context.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
        listenBrainz.Played(account.Id);
    }

    public Task StartPlayingAsync(
        Account account,
        string songId,
        TimeSpan? songLength,
        string playerName,
        CancellationToken cancellationToken)
    {
        playing.List(account, songId, playerName, songLength, NowPlayingSpan.Of(songLength), timeline: null);
        listenBrainz.Playing(account.Id, songId);
        return Task.CompletedTask;
    }

    public async Task ReportPlaybackAsync(Account account, PlaybackReport report, CancellationToken cancellationToken)
    {
        var timeline = report.Timeline;
        if (timeline.State != PlaybackState.Stopped)
        {
            var listedFor = PlaybackRules.ListedFor(timeline, report.SongLength);
            var isListed = playing.List(account, report.SongId, report.PlayerName, report.SongLength, listedFor, timeline);
            if (isListed && timeline.State is PlaybackState.Starting or PlaybackState.Playing)
            {
                listenBrainz.Playing(account.Id, report.SongId);
            }

            return;
        }

        if (playing.TryEnd(account, report)
            && !report.IsScrobbleIgnored
            && PlaybackRules.IsPlay(timeline.Position, report.SongLength))
        {
            await RecordAsync(account, [new Play(report.SongId, report.AlbumId, time.GetUtcNow())], cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public Task<IReadOnlyList<PlayingNow>> GetPlayingNowAsync(CancellationToken cancellationToken) =>
        Task.FromResult(playing.Now());

    private static IQueryable<Tally> AlbumTallies(ListeningDbContext context, Account account) =>
        context.Plays
            .Where(play => play.AccountId == account.Id && play.AlbumId != null)
            .GroupBy(play => play.AlbumId!)
            .Select(album => new Tally { Id = album.Key, Count = album.LongCount(), LastAt = album.Max(play => play.At) });

    // A class with initialisers, since a query cannot be ordered after building a record by its constructor.
    private sealed class Tally
    {
        public required string Id { get; init; }
        public long Count { get; init; }
        public DateTimeOffset LastAt { get; init; }
    }
}
