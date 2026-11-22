using Fonoteca.Api.Listening;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// <c>getNowPlaying</c>: what each account's client last said it is playing.
/// </summary>
/// <remarks>
/// <b>Every account's entry, to every account</b>, as the protocol says and
/// Navidrome does; hearts, plays and tags are an account's own, but this is
/// the one method whose point is to show the others. A song is listed until
/// its own length has passed, else <see cref="UnknownLengthLifetime"/>: a
/// client that dies never says it stopped.
/// </remarks>
public static partial class SubsonicEndpoints
{
    private static readonly TimeSpan UnknownLengthLifetime = TimeSpan.FromMinutes(10);

    private static async Task<IResult> GetNowPlaying(
        NowPlayingBoard board,
        FonotecaDbContext db,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var playing = board.All();
        List<MediaFileId> files = [.. playing.Values.Select(entry => entry.File).Distinct()];

        var songs = (await SongsAsync(db, db.MediaFiles.AsNoTracking().Where(file => files.Contains(file.Id)), cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(song => song.Id);

        var names = await db.Users
            .Where(account => playing.Keys.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, account => account.UserName!, cancellationToken)
            .ConfigureAwait(false);

        var entries = playing
            .Where(entry => names.ContainsKey(entry.Key) && songs.ContainsKey(SubsonicIds.Song(entry.Value.File)))
            .Select(entry => (Account: entry.Key, entry.Value, Song: songs[SubsonicIds.Song(entry.Value.File)]))
            .Where(entry => now - entry.Value.StartedUtc <= (entry.Song.DurationSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : UnknownLengthLifetime))
            .OrderBy(entry => entry.Value.StartedUtc)
            .ToList();

        return SubsonicResult.Ok("nowPlaying", root =>
            root.Children("entry", entries, (writer, entry) =>
            {
                WriteSong(writer, entry.Song);
                writer.Attr("username", names[entry.Account]);
                writer.Attr("minutesAgo", (int)(now - entry.Value.StartedUtc).TotalMinutes);
                writer.Attr("playerId", 0);
                writer.Attr("playerName", entry.Value.PlayerName);
            }));
    }
}
