using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Organise;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Playlists;

internal sealed class LibraryPlaylists(
    IDbContextFactory<LibraryDbContext> database,
    PlaylistFiles files,
    PlaylistWrites writes,
    PlaylistResolver resolver,
    PlaylistEntries entries,
    SmartSongs smartSongs) : ILibraryPlaylists
{
    private const int MostChoices = 500;
    private const string MissingPrefix = "missing:";

    public async Task<IReadOnlyList<PlaylistRecord>> GetAllAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        var stored = await files.ReadAllAsync(cancellationToken).ConfigureAwait(false);
        var records = await resolver.ResolveAsync(stored, scope, cancellationToken).ConfigureAwait(false);
        return [.. records.OrderBy(record => record.Summary.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(record => record.Summary.Id, StringComparer.Ordinal)];
    }

    public async Task<PlaylistRecord?> FindAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken) =>
        await files.FindAsync(playlistId, cancellationToken).ConfigureAwait(false) is { } stored
            ? (await resolver.ResolveAsync([stored], scope, cancellationToken).ConfigureAwait(false))[0]
            : null;

    public Task<PlaylistRecord> CreateAsync(string name, string? owner, bool isPrivate, CancellationToken cancellationToken) =>
        writes.InTurnAsync(async () =>
        {
            await writes.RequireAsync(cancellationToken).ConfigureAwait(false);
            var document = new PlaylistDocument { Name = name, Owner = owner, IsPrivate = isPrivate };
            var stored = await files.WriteAsync(files.FreeFileName(name), document, cancellationToken).ConfigureAwait(false);
            return (await resolver.ResolveAsync([stored], MusicScope.Everything, cancellationToken).ConfigureAwait(false))[0];
        }, cancellationToken);

    public Task<PlaylistRecord?> ChangeAsync(
        string playlistId,
        MusicScope scope,
        Func<PlaylistRecord, Task<PlaylistChange>> change,
        CancellationToken cancellationToken) =>
        writes.InTurnAsync(async () =>
        {
            await writes.RequireAsync(cancellationToken).ConfigureAwait(false);
            if (await files.FindAsync(playlistId, cancellationToken).ConfigureAwait(false) is not { } stored)
            {
                return null;
            }

            RequireWritable(stored);
            var record = (await resolver.ResolveAsync([stored], scope, cancellationToken).ConfigureAwait(false))[0];
            var wanted = await change(record).ConfigureAwait(false);
            var document = await ChangedAsync(stored, record, wanted, cancellationToken).ConfigureAwait(false);
            var written = await files.WriteAsync(stored.FileName, document, cancellationToken).ConfigureAwait(false);
            var isRenamed = wanted.Name is { } name && FileNameOf(name) != Path.GetFileNameWithoutExtension(stored.FileName);
            var fileName = isRenamed ? files.Rename(written, files.FreeFileName(wanted.Name!)) : stored.FileName;
            return await FindAsync(PlaylistFiles.IdPrefix + Path.GetFileNameWithoutExtension(fileName), scope, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);

    public Task<bool> DeleteAsync(string playlistId, CancellationToken cancellationToken) =>
        writes.InTurnAsync(async () =>
        {
            await writes.RequireAsync(cancellationToken).ConfigureAwait(false);
            if (await files.FindAsync(playlistId, cancellationToken).ConfigureAwait(false) is not { } stored)
            {
                return false;
            }

            try
            {
                files.Trash(stored);
            }
            catch (FileManagerRefusedException noTrash)
            {
                throw new PlaylistRefusedException(PlaylistRefusal.NoTrash, noTrash.Message);
            }

            return true;
        }, cancellationToken);

    public async Task<SmartPreview> PreviewAsync(SmartRules rules, MusicScope scope, CancellationToken cancellationToken)
    {
        RequireRunnable(rules);
        return PreviewOf(await smartSongs.FindAsync(rules, scope, cancellationToken).ConfigureAwait(false));
    }

    public async Task<SmartSaveResult> CreateSmartAsync(string name, SmartRules rules, string? owner, MusicScope scope, CancellationToken cancellationToken)
    {
        var preview = await PreviewAsync(rules, scope, cancellationToken).ConfigureAwait(false);
        return await writes.InTurnAsync(async () =>
        {
            if (!await writes.AreAllowedAsync(cancellationToken).ConfigureAwait(false))
            {
                return new SmartSaveResult(false, preview, null);
            }

            await writes.RequireAsync(cancellationToken).ConfigureAwait(false);
            var document = await entries.SmartDocumentAsync(new PlaylistDocument { Name = name, Owner = owner }, rules, cancellationToken).ConfigureAwait(false);
            var stored = await files.WriteAsync(files.FreeFileName(name), document, cancellationToken).ConfigureAwait(false);
            return new SmartSaveResult(true, preview, (await resolver.ResolveAsync([stored], scope, cancellationToken).ConfigureAwait(false))[0]);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<SmartSaveResult?> SaveRulesAsync(string playlistId, SmartRules rules, MusicScope scope, CancellationToken cancellationToken)
    {
        var preview = await PreviewAsync(rules, scope, cancellationToken).ConfigureAwait(false);
        return await writes.InTurnAsync(async () =>
        {
            if (await files.FindAsync(playlistId, cancellationToken).ConfigureAwait(false) is not { Document.SmartRules: not null } stored)
            {
                return null;
            }

            if (!await writes.AreAllowedAsync(cancellationToken).ConfigureAwait(false))
            {
                return new SmartSaveResult(false, preview, (await resolver.ResolveAsync([stored], scope, cancellationToken).ConfigureAwait(false))[0]);
            }

            await writes.RequireAsync(cancellationToken).ConfigureAwait(false);
            RequireWritable(stored);
            var document = await entries.SmartDocumentAsync(stored.Document, rules, cancellationToken).ConfigureAwait(false);
            var written = await files.WriteAsync(stored.FileName, document, cancellationToken).ConfigureAwait(false);
            return new SmartSaveResult(true, preview, (await resolver.ResolveAsync([written], scope, cancellationToken).ConfigureAwait(false))[0]);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SmartField>> GetSmartFieldsAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var songs = context.Songs.Within(scope).AsNoTracking();
        var formats = await songs.Where(song => song.Codec != null).Select(song => song.Codec!).Distinct().OrderBy(codec => codec).Take(MostChoices)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var genres = await songs.SelectMany(song => song.Genres).Distinct().OrderBy(genre => genre).Take(MostChoices)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. SmartFields.All.Select(field => field.Id switch
        {
            SmartFields.Format => field with { Choices = formats },
            SmartFields.Genre => field with { Choices = genres },
            _ => field,
        })];
    }

    private static SmartPreview PreviewOf(IReadOnlyList<PlacedSong> placed)
    {
        var songs = placed.Select(each => each.Song).ToList();
        return new SmartPreview(songs, songs.Aggregate(TimeSpan.Zero, (total, song) => total + (song.Duration ?? TimeSpan.Zero)));
    }

    private async Task<PlaylistDocument> ChangedAsync(StoredPlaylist stored, PlaylistRecord record, PlaylistChange wanted, CancellationToken cancellationToken)
    {
        var document = stored.Document with
        {
            Name = wanted.Name ?? stored.Document.Name,
            Comment = wanted.Comment is null ? stored.Document.Comment : wanted.Comment.Length == 0 ? null : wanted.Comment,
            IsPrivate = wanted.IsPublic is { } isPublic ? !isPublic : stored.Document.IsPrivate,
        };
        if (wanted.Keys is not { } keys)
        {
            return document;
        }

        if (stored.Document.SmartRules is not null)
        {
            throw new PlaylistRefusedException(PlaylistRefusal.SmartPlaylist, "The songs of a smart playlist are its rules' to choose");
        }

        return document with { Entries = await EntriesForAsync(stored.Document.Entries, record.Lines, keys, cancellationToken).ConfigureAwait(false) };
    }

    // Each key takes the line it had, with its comments, in the order of the keys; a song not in the playlist gets a new line.
    private async Task<List<PlaylistEntry>> EntriesForAsync(
        IReadOnlyList<PlaylistEntry> current,
        IReadOnlyList<PlaylistLine> lines,
        IReadOnlyList<string> keys,
        CancellationToken cancellationToken)
    {
        var pool = lines.Select((line, index) => (line.Key, Entry: current[index]))
            .ToLookup(pair => pair.Key, pair => pair.Entry)
            .ToDictionary(group => group.Key, group => new Queue<PlaylistEntry>(group));
        var added = await entries.FindBestCopiesAsync(
            [.. keys.Where(key => !pool.ContainsKey(key) && !key.StartsWith(MissingPrefix, StringComparison.Ordinal))],
            MusicScope.Everything,
            cancellationToken).ConfigureAwait(false);

        var result = new List<PlaylistEntry>();
        foreach (var key in keys)
        {
            if (pool.TryGetValue(key, out var queue) && queue.Count > 0)
            {
                result.Add(queue.Dequeue());
            }
            else if (added.TryGetValue(key, out var placed) && entries.EntryOf(placed) is { } entry)
            {
                result.Add(entry);
            }
        }

        return result;
    }

    private static string FileNameOf(string name) => Path.GetFileNameWithoutExtension(FileNames.Sanitised(name + ".m3u8"));

    private static void RequireWritable(StoredPlaylist stored)
    {
        if (!stored.IsWritable)
        {
            throw new PlaylistRefusedException(PlaylistRefusal.NotWritable, "The file is not UTF-8, so a write would damage it");
        }
    }

    private static void RequireRunnable(SmartRules rules)
    {
        if (SmartRulesCheck.Problem(rules) is { } problem)
        {
            throw new PlaylistRefusedException(PlaylistRefusal.BadRules, problem);
        }
    }
}
