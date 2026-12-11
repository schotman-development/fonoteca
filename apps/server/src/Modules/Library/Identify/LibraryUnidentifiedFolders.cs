using System.Globalization;
using System.Text.Json;
using Fonoteca.Library.Index;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Quality;
using Fonoteca.Library.Writing;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Identify;

/// <summary>
/// A folder is open while some of its songs are held by no album and no answer stands: a person's answer
/// stands while the folder holds as many such files as when it was given. The files' facts are read for the
/// open folders at each list; the count the sidebar polls reads only a grouped count.
/// ponytail: a library of thousands of open folders reads all their files at each list; page it then.
/// </summary>
internal sealed class LibraryUnidentifiedFolders(IDbContextFactory<LibraryDbContext> database, IMusicBrainz musicBrainz, IFolderFiling filing)
    : IUnidentifiedFolders
{
    private const string NotAnAlbum = "notAnAlbum";

    public async Task<int> CountAsync(CancellationToken cancellationToken) =>
        (await OpenAsync(cancellationToken).ConfigureAwait(false)).Count;

    public async Task<IReadOnlyList<UnidentifiedQuestion>> ListAsync(CancellationToken cancellationToken)
    {
        var open = await OpenAsync(cancellationToken).ConfigureAwait(false);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var ids = open.Select(folder => folder.Id).ToArray();
        var songs = context.Songs.AsNoTracking().Where(song => song.AlbumId == null && ids.Contains(song.FolderId!));
        var formats = await songs.FormatsAsync(cancellationToken).ConfigureAwait(false);
        var files = (await songs.ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(song => song.FolderId!)
            .ToDictionary(group => group.Key, group => FolderFiles.Of(group));
        return [.. Queue.Sorted(open).Select(folder =>
        {
            var held = files[folder.Id];
            return new UnidentifiedQuestion(
                folder.Id, folder.Path, folder.RootId, folder.Path, folder.Files,
                formats.GetValueOrDefault(folder.Id)?.Text, held.Duration,
                held.Tagged.Album, held.Tagged.AlbumArtist, held.Tagged.Disc, held.Tagged.Year,
                held.HasMusicBrainzId, folder.Added);
        })];
    }

    public async Task<QueuePlace<UnidentifiedQuestion>?> FindAsync(string id, CancellationToken cancellationToken) =>
        Queue.Place(await ListAsync(cancellationToken).ConfigureAwait(false), id);

    public async Task<IReadOnlyList<MusicBrainzReleaseHit>?> SearchReleasesAsync(string id, string? text, CancellationToken cancellationToken)
    {
        if (await FindOpenAsync(id, cancellationToken).ConfigureAwait(false) is not { } folder)
        {
            return null;
        }

        text = text?.Trim();
        if (Guid.TryParse(text, out var releaseId))
        {
            var release = await FindReleaseAsync(releaseId, cancellationToken).ConfigureAwait(false);
            return [new(release.Id, release.Title, release.ArtistCredit, release.Date, release.Country, release.Media.Sum(medium => medium.Tracks.Count), 100, release.ReleaseGroupId)];
        }

        var tagged = (await ReadFilesAsync(folder.Id, cancellationToken).ConfigureAwait(false)).Tagged;
        var query = string.IsNullOrEmpty(text) ? ReleaseQuery.ForTags(tagged.Album, tagged.AlbumArtist) : ReleaseQuery.ForWords(text);
        return query is null ? [] : await SearchAsync(query, cancellationToken).ConfigureAwait(false);
    }

    public async Task<FolderComparison?> CompareAsync(string id, Guid releaseId, int? disc, CancellationToken cancellationToken)
    {
        if (await FindOpenAsync(id, cancellationToken).ConfigureAwait(false) is not { } folder)
        {
            return null;
        }

        var release = await FindReleaseAsync(releaseId, cancellationToken).ConfigureAwait(false);
        var files = await ReadFilesAsync(folder.Id, cancellationToken).ConfigureAwait(false);
        var fit = ChooseDisc(files, release, disc);
        return new FolderComparison(
            new(release.Id, release.Title, release.ArtistCredit, FilingPlans.YearOf(release.Date), release.Media.Sum(medium => medium.Tracks.Count), release.Media.Count),
            fit.Medium.Position,
            files.Files.Count,
            fit.FitCount,
            [.. release.Media.Select(medium => new DiscOption(medium.Position, medium.Title, medium.Tracks.Count, FolderFit.Lay(files.Files, medium).FitCount))],
            fit.Seats);
    }

    public Task<FilingPlan?> PlanAsync(string id, FilingChoice choice, CancellationToken cancellationToken) =>
        PlanOpenAsync(id, choice, cancellationToken);

    public async Task<Answered?> FileAsync(string id, FilingChoice choice, CancellationToken cancellationToken)
    {
        if (await FindOpenAsync(id, cancellationToken).ConfigureAwait(false) is not { } folder)
        {
            return null;
        }

        var (plan, built) = await BuildAsync(folder.Id, folder.Path, choice, cancellationToken).ConfigureAwait(false);
        if (plan.UnseatedFiles > 0)
        {
            throw new FilingRefusedException(FilingRefusal.FilesWithoutTrack);
        }

        if (built.Files.Any(file => TagPlanner.Refusal(file.Edit) is not null))
        {
            throw new FilingRefusedException(FilingRefusal.TagsRefused);
        }

        // Written before it is kept: a filing refused for its place being taken stays a question.
        await filing.WriteFilingAsync(built, cancellationToken).ConfigureAwait(false);
        return await AnswerAsync(id, JsonSerializer.Serialize(choice), cancellationToken).ConfigureAwait(false);
    }

    public async Task<FilingWriteResult?> WriteFiledAsync(string id, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var kept = await context.Decisions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Kind == Decisions.Unidentified && row.Subject == id, cancellationToken)
            .ConfigureAwait(false);
        var folder = await context.Folders.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);
        if (kept is null || kept.Answer == NotAnAlbum || folder is null
            || JsonSerializer.Deserialize<FilingChoice>(kept.Answer) is not { } choice)
        {
            return null;
        }

        var (_, built) = await BuildAsync(id, folder.Path, choice, cancellationToken).ConfigureAwait(false);
        return await filing.WriteFilingAsync(built, cancellationToken).ConfigureAwait(false);
    }

    public Task<Answered?> RefuseAsync(string id, CancellationToken cancellationToken) =>
        AnswerAsync(id, NotAnAlbum, cancellationToken);

    public async Task<Answered?> SkipAsync(string id, CancellationToken cancellationToken)
    {
        var sorted = Queue.Sorted(await OpenAsync(cancellationToken).ConfigureAwait(false));
        var index = sorted.FindIndex(folder => folder.Id == id);
        return index < 0 ? null : new Answered(Queue.NextOf(sorted, index));
    }

    private async Task<FilingPlan?> PlanOpenAsync(string id, FilingChoice choice, CancellationToken cancellationToken) =>
        await FindOpenAsync(id, cancellationToken).ConfigureAwait(false) is { } folder
            ? (await BuildAsync(folder.Id, folder.Path, choice, cancellationToken).ConfigureAwait(false)).Plan
            : null;

    /// <summary>The plan a person is shown and the filing that carries it out, made from one reading of the folder.</summary>
    private async Task<(FilingPlan Plan, FolderFiling Filing)> BuildAsync(string folderId, string folderPath, FilingChoice choice, CancellationToken cancellationToken)
    {
        var release = await FindReleaseAsync(choice.Release, cancellationToken).ConfigureAwait(false);
        var files = await ReadFilesAsync(folderId, cancellationToken).ConfigureAwait(false);
        var leftOut = choice.LeftOut.ToHashSet();
        if (!leftOut.IsSubsetOf(files.Files.Select(file => file.Id)))
        {
            throw new FilingRefusedException(FilingRefusal.UnknownFile);
        }

        var fit = ChooseDisc(files, release, choice.Disc);
        var plan = FilingPlans.Build(folderPath, files.Tagged, release, fit, leftOut);

        // A folder with files left out is not one album, so it stays where it is, as the old server held.
        var toFolder = leftOut.Count == 0 ? plan.ToFolder : null;
        return (plan, new FolderFiling(folderId, toFolder, FilingTags.For(release, fit, leftOut)));
    }

    private static DiscFit ChooseDisc(FolderFiles files, MusicBrainzRelease release, int? disc) =>
        FolderFit.Choose(files.Files, release.Media, disc) ?? throw new FilingRefusedException(FilingRefusal.UnknownDisc);

    private async Task<Answered?> AnswerAsync(string id, string answer, CancellationToken cancellationToken)
    {
        var sorted = Queue.Sorted(await OpenAsync(cancellationToken).ConfigureAwait(false));
        var index = sorted.FindIndex(folder => folder.Id == id);
        if (index < 0)
        {
            return null;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.KeepAsync(Decisions.Unidentified, id, answer, sorted[index].Files.ToString(CultureInfo.InvariantCulture), cancellationToken)
            .ConfigureAwait(false);
        return new Answered(Queue.NextOf(sorted, index));
    }

    private async Task<OpenFolder?> FindOpenAsync(string id, CancellationToken cancellationToken) =>
        (await OpenAsync(cancellationToken).ConfigureAwait(false)).Find(folder => folder.Id == Text.Askable(id));

    private async Task<List<OpenFolder>> OpenAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var counts = await context.Songs.AsNoTracking()
            .Where(song => song.AlbumId == null && song.FolderId != null)
            .GroupBy(song => song.FolderId!)
            .Select(group => new { FolderId = group.Key, Files = group.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var decided = await context.ReadAsync(Decisions.Unidentified, cancellationToken).ConfigureAwait(false);
        var undecided = counts
            .Where(count => !(decided.TryGetValue(count.FolderId, out var answer) && answer.Basis == count.Files.ToString(CultureInfo.InvariantCulture)))
            .ToDictionary(count => count.FolderId, count => count.Files);
        var ids = undecided.Keys.ToArray();
        var folders = await context.Folders.AsNoTracking()
            .Where(folder => ids.Contains(folder.Id))
            .Select(folder => new { folder.Id, folder.RootId, folder.Path, folder.Added })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. folders.Select(folder => new OpenFolder(folder.Id, folder.RootId, folder.Path, undecided[folder.Id], folder.Added))];
    }

    private async Task<FolderFiles> ReadFilesAsync(string folderId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return FolderFiles.Of(await context.Songs.AsNoTracking()
            .Where(song => song.AlbumId == null && song.FolderId == folderId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false));
    }

    private async Task<MusicBrainzRelease> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        try
        {
            return await musicBrainz.FindReleaseAsync(releaseId, cancellationToken).ConfigureAwait(false)
                ?? throw new FilingRefusedException(FilingRefusal.UnknownRelease);
        }
        catch (MusicBrainzUnavailableException)
        {
            throw new FilingRefusedException(FilingRefusal.MusicBrainzUnavailable);
        }
    }

    private async Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        try
        {
            return await musicBrainz.SearchReleasesAsync(query, cancellationToken).ConfigureAwait(false);
        }
        catch (MusicBrainzUnavailableException)
        {
            throw new FilingRefusedException(FilingRefusal.MusicBrainzUnavailable);
        }
    }

    private sealed record OpenFolder(string Id, int RootId, string Path, int Files, DateTimeOffset Added) : IQuestion
    {
        public string Title => Path;
    }
}
