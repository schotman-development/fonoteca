using Fonoteca.Api.Endpoints;
using Fonoteca.Api.Library;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// Smart playlists for a client: <c>fonotecaSmartPlaylists</c>, versions 1 and 2.
/// </summary>
/// <remarks>
/// <b>The rules are the library's own</b> (<see cref="SmartPlaylistWire"/>
/// translates them), saved by the playlist endpoints' own handlers, so a
/// playlist made here is the web client's too and the other way round.
/// <b>The songs are the requesting account's.</b> The m3u file holds the
/// owner's songs for every player that reads it (ADR 0018's exception to
/// "never scope a playlist by account"); a client asks what the rules come to
/// for the account signed in, whose hearts, plays, ratings and tags they read.
/// That evaluation is kept for a minute per playlist and account, which is as
/// stale as a song count may be, and is dealt from the hour so a random order
/// holds still while somebody listens.
/// </remarks>
public static partial class SubsonicEndpoints
{
    private static readonly TimeSpan SmartSongsStayFor = TimeSpan.FromSeconds(60);

    private const string SmartSongsFromRules = "A smart playlist's songs come from its rules.";

    private static async Task<IResult> CreateSmartPlaylist(
        HttpContext http,
        FonotecaDbContext db,
        PlaylistFiles files,
        UserManager<Account> users,
        IClock clock,
        IMemoryCache cache,
        CancellationToken cancellationToken)
    {
        if (Text(http, "name") is not { } name) return SubsonicResult.Error(10, "Required parameter is missing: name.");
        if (Text(http, "rules") is not { } rules) return SubsonicResult.Error(10, "Required parameter is missing: rules.");

        var parsed = SmartPlaylistWire.Parse(rules);

        if (parsed.Problem is { } problem) return SubsonicResult.Error(10, problem);

        var created = await CatalogueEndpoints
            .CreateSmartPlaylist(new SmartPlaylistRequest(name, parsed.Criteria), http.User, users, db, files, clock, cancellationToken)
            .ConfigureAwait(false);

        if (created.Result is not Ok<PlaylistResponse> { Value: { } playlist })
        {
            return Refusal(created.Result) ?? SubsonicResult.Error(0, "The playlist could not be made.");
        }

        return await SmartPlaylistAsync(http, db, cache, clock, new PlaylistId(Guid.Parse(playlist.Id)), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IResult> UpdateSmartPlaylist(
        HttpContext http,
        FonotecaDbContext db,
        PlaylistFiles files,
        UserManager<Account> users,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (Text(http, "playlistId") is not { } id) return SubsonicResult.Error(10, "Required parameter is missing: playlistId.");

        if (SubsonicIds.AsPlaylist(id) is not { } smart)
        {
            return await ReadAsync(id, db, files, cancellationToken).ConfigureAwait(false) is { } read && Refusal(read) is null
                ? SubsonicResult.Error(0, "This playlist is not a smart playlist.")
                : SubsonicResult.Error(70, "No such playlist.");
        }

        SmartCriteria? criteria = null;

        if (Text(http, "rules") is { } rules)
        {
            var parsed = SmartPlaylistWire.Parse(rules);

            if (parsed.Problem is { } problem) return SubsonicResult.Error(10, problem);

            criteria = parsed.Criteria;
        }

        var updated = await CatalogueEndpoints
            .UpdateSmartPlaylist(smart.Value, new SmartPlaylistRequest(Text(http, "name"), criteria), http.User, users, db, files, clock, cancellationToken)
            .ConfigureAwait(false);

        return Refusal(updated.Result) ?? SubsonicResult.Ok();
    }

    /// <summary>A smart playlist as the account signed in sees it.</summary>
    private static async Task<IResult> SmartPlaylistAsync(
        HttpContext http,
        FonotecaDbContext db,
        IMemoryCache cache,
        IClock clock,
        PlaylistId id,
        CancellationToken cancellationToken)
    {
        var playlist = await db.SmartPlaylists.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);

        if (playlist is null) return SubsonicResult.Error(70, "No such playlist.");

        var songs = await SmartSongsAsync(db, cache, clock, playlist, cancellationToken).ConfigureAwait(false);

        return await PlaylistResultAsync(
                http,
                db,
                PlaylistKind.Smart,
                playlist.Id.Value.ToString(),
                playlist.Name,
                playlist.ChangedUtc,
                [.. songs.Select(song => song.Copy.Id)],
                SmartRulesOf(playlist),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>What a smart playlist's rules come to for the account signed in.</summary>
    private static Task<List<SmartSong>> SmartSongsAsync(
        FonotecaDbContext db,
        IMemoryCache cache,
        IClock clock,
        SmartPlaylist playlist,
        CancellationToken cancellationToken)
    {
        var account = db.AccountId!.Value;

        return cache.GetOrCreateAsync(
            (playlist.Id, account, playlist.ChangedUtc),
            async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = SmartSongsStayFor;

                var now = clock.UtcNow;
                var criteria = SmartRules.Parse(playlist.CriteriaJson) ?? new SmartCriteria(new SmartRule(SmartMatch.All, [], null, null, null, null), SmartSort.Added, false, null);

                return await SmartQuery
                    .SongsAsync(db, criteria, $"{playlist.Id.Value:N}:{now:yyyyMMddHH}", now, account, cancellationToken)
                    .ConfigureAwait(false);
            })!;
    }

    /// <summary>The rules as a client reads them; null where it has no word for them.</summary>
    private static string? SmartRulesOf(SmartPlaylist playlist) =>
        SmartRules.Parse(playlist.CriteriaJson) is { } criteria ? SmartPlaylistWire.Describe(criteria) : null;
}
