using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Scan;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Playlists;

/// <summary>
/// After every scan the playlist files are brought in step with the index. A line follows its song:
/// where its file went, the song id it carries says where, and where the audio at its path changed the
/// line takes the new song; a line whose song is nowhere stays as written. A smart playlist is written
/// whole again, since the songs its rules choose have moved. Nothing is written where nothing changed.
/// </summary>
internal sealed class PlaylistRefresh(
    IDbContextFactory<LibraryDbContext> database,
    PlaylistFiles files,
    PlaylistWrites writes,
    PlaylistPlaces places,
    PlaylistEntries entries) : IScanFinished
{
    private sealed record Held(string SongId, Song Song);

    public async Task ScanFinishedAsync(CancellationToken cancellationToken)
    {
        if (!await writes.AreAllowedAsync(cancellationToken).ConfigureAwait(false) || !files.IsMounted())
        {
            return;
        }

        await writes.InTurnAsync(async () =>
        {
            foreach (var stored in (await files.ReadAllAsync(cancellationToken).ConfigureAwait(false)).Where(playlist => playlist.IsWritable))
            {
                await RefreshAsync(stored, cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task RefreshAsync(StoredPlaylist stored, CancellationToken cancellationToken)
    {
        var rules = stored.Document.SmartRules is { } json ? SmartRules.FromJson(json) : null;
        var refreshed = stored.Document.SmartRules is null
            ? await RepointedAsync(stored.Document, cancellationToken).ConfigureAwait(false)
            : rules is not null && SmartRulesCheck.Problem(rules) is null
                ? await entries.SmartDocumentAsync(stored.Document, rules, cancellationToken).ConfigureAwait(false)
                : stored.Document;

        if (PlaylistText.Render(refreshed) != PlaylistText.Render(stored.Document))
        {
            await files.WriteAsync(stored.FileName, refreshed, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<PlaylistDocument> RepointedAsync(PlaylistDocument document, CancellationToken cancellationToken)
    {
        var atPath = await FindAtPathsAsync(document, cancellationToken).ConfigureAwait(false);
        var lost = document.Entries
            .Where(entry => entry.SongId is not null && !(places.Resolve(entry.Location) is { } place && atPath.TryGetValue(place, out var found) && found.SongId == entry.SongId))
            .Select(entry => entry.SongId!)
            .ToList();
        var moved = await entries.FindBestCopiesAsync(lost, MusicScope.Everything, cancellationToken).ConfigureAwait(false);
        return document with { Entries = [.. document.Entries.Select(entry => Followed(entry, atPath, moved))] };
    }

    private PlaylistEntry Followed(PlaylistEntry entry, Dictionary<SongPlace, Held> atPath, Dictionary<string, PlacedSong> moved)
    {
        var here = places.Resolve(entry.Location) is { } place && atPath.TryGetValue(place, out var found) ? found : null;
        if (entry.SongId is { } id && here?.SongId != id && moved.TryGetValue(id, out var elsewhere) && entries.EntryOf(elsewhere) is { } relocated)
        {
            return relocated with { Foreign = entry.Foreign };
        }

        return here is null ? entry : PlaylistEntries.EntryOf(here.Song, entry.Location) with { Foreign = entry.Foreign };
    }

    private async Task<Dictionary<SongPlace, Held>> FindAtPathsAsync(PlaylistDocument document, CancellationToken cancellationToken)
    {
        var wanted = document.Entries.Select(entry => places.Resolve(entry.Location)).OfType<SongPlace>().ToHashSet();
        var paths = wanted.Select(place => place.Path).Distinct().ToArray();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.Songs.AsNoTracking()
            .Where(song => paths.Contains(song.Path))
            .Select(song => new { song.RootId, song.Path, song.SongId, song.Song })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Where(row => wanted.Contains(new SongPlace(row.RootId, row.Path)))
            .ToDictionary(row => new SongPlace(row.RootId, row.Path), row => new Held(row.SongId, row.Song));
    }
}
