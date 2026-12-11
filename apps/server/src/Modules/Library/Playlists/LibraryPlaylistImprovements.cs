using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Playlists;

internal sealed class LibraryPlaylistImprovements(
    IDbContextFactory<LibraryDbContext> database,
    ILibraryPlaylists playlists,
    ILibraryHeldQuality heldQuality,
    IBetterQualityOffers offers) : IPlaylistImprovements
{
    private sealed record Candidate(
        string SongId, string? RecordingId, string TitleKey, string ArtistKey, int RootId, string Path,
        int? BitDepth, int? SamplingRate, int? BitRateKbps, Song Song) : ICopy;

    public async Task<PlaylistImprovements?> FindAsync(string playlistId, string accountId, MusicScope scope, CancellationToken cancellationToken)
    {
        if (await StaticAsync(playlistId, scope, cancellationToken).ConfigureAwait(false) is not { } record)
        {
            return null;
        }

        return new PlaylistImprovements(
            await FindRelinksAsync(record, scope, cancellationToken).ConfigureAwait(false),
            await FindBetterQualityAsync(record, accountId, scope, cancellationToken).ConfigureAwait(false),
            PlaylistDuplicates.In(record.Lines));
    }

    public async Task<int?> RelinkMissingFilesAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken)
    {
        var relinked = 0;
        var changed = await playlists.ChangeAsync(playlistId, scope, async record =>
        {
            var found = (await FindRelinksAsync(record, scope, cancellationToken).ConfigureAwait(false)).ToDictionary(suggestion => suggestion.Position);
            relinked = found.Count;
            return new PlaylistChange { Keys = [.. record.Lines.Select((line, position) => found.TryGetValue(position, out var suggestion) ? suggestion.Found.Id : line.Key)] };
        }, cancellationToken).ConfigureAwait(false);
        return changed is null ? null : relinked;
    }

    public async Task<int?> RemoveDuplicatesAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken)
    {
        var removed = 0;
        var changed = await playlists.ChangeAsync(playlistId, scope, record =>
        {
            var repeats = PlaylistDuplicates.In(record.Lines).SelectMany(suggestion => suggestion.Positions.Skip(1)).ToHashSet();
            removed = repeats.Count;
            return Task.FromResult(new PlaylistChange { Keys = [.. record.Lines.Where((_, position) => !repeats.Contains(position)).Select(line => line.Key)] });
        }, cancellationToken).ConfigureAwait(false);
        return changed is null ? null : removed;
    }

    private async Task<PlaylistRecord?> StaticAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken) =>
        await playlists.FindAsync(playlistId, scope, cancellationToken).ConfigureAwait(false) is { Rules: null } record ? record : null;

    private async Task<IReadOnlyList<RelinkSuggestion>> FindRelinksAsync(PlaylistRecord record, MusicScope scope, CancellationToken cancellationToken)
    {
        var missing = record.Lines.Select((line, position) => (Line: line, Position: position))
            .Where(each => each.Line.Song is null && each.Line.Title is not null)
            .ToList();
        if (missing.Count == 0)
        {
            return [];
        }

        var titleKeys = missing.Select(each => Text.Fold(each.Line.Title!)).Distinct().ToArray();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var candidates = await context.Songs.Within(scope).AsNoTracking()
            .Where(song => titleKeys.Contains(song.TitleKey))
            .Select(song => new Candidate(song.SongId, song.RecordingId, song.TitleKey, song.ArtistKey, song.RootId, song.Path, song.BitDepth, song.SamplingRate, song.BitRateKbps, song.Song))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var suggestions = new List<RelinkSuggestion>();
        foreach (var (line, position) in missing)
        {
            var title = Text.Fold(line.Title!);
            var artist = Text.Fold(line.Artist ?? "");
            var same = candidates.Where(candidate => candidate.TitleKey == title && (artist.Length == 0 || candidate.ArtistKey == artist)).ToList();
            if (same.Count > 0)
            {
                var found = CopyRank.Best(same).Song;
                suggestions.Add(new RelinkSuggestion(position, line.Location, line.Title, line.Artist, ListedFormat(line.Location), found, FormatOf(found)));
            }
        }

        return suggestions;
    }

    private async Task<IReadOnlyList<BetterQualitySuggestion>> FindBetterQualityAsync(
        PlaylistRecord record,
        string accountId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var albumIds = record.Lines.Select(line => line.Song?.AlbumId).OfType<string>().Distinct().ToList();
        if (albumIds.Count == 0)
        {
            return [];
        }

        var held = (await heldQuality.FindAsync(albumIds, scope, cancellationToken).ConfigureAwait(false)).ToDictionary(album => album.AlbumId);
        var better = await offers.FindAsync(accountId, albumIds, cancellationToken).ConfigureAwait(false);
        return [.. better.Where(offer => held.ContainsKey(offer.HeldAlbumId)).Select(offer =>
        {
            var album = held[offer.HeldAlbumId];
            return new BetterQualitySuggestion(album.AlbumId, album.Artist, album.Title, album.Format, offer.OfferedFormat, offer.ProviderId, offer.OfferedAlbumId);
        })];
    }

    private static string ListedFormat(string location) => Path.GetExtension(location).TrimStart('.').ToUpperInvariant();

    private static string FormatOf(Song song) => FileFormat.Text(song.Suffix, song.BitDepth, song.SamplingRate, song.BitRateKbps);
}
