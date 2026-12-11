using Fonoteca.Library.Needs;
using Fonoteca.Library.Writing;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Identify;

/// <param name="Id">The folder's id.</param>
/// <param name="Title">The folder's path, which the queue is sorted by.</param>
/// <param name="FileCount">Files in the folder that no album holds.</param>
/// <param name="Album">What most files tag as the album; the artist, album artist else artist; the disc, year and id likewise.</param>
/// <param name="HasMusicBrainzId">Whether any file carries a MusicBrainz release id.</param>
public sealed record UnidentifiedQuestion(
    string Id,
    string Title,
    int RootId,
    string Path,
    int FileCount,
    string? Format,
    TimeSpan? Duration,
    string? Album,
    string? Artist,
    int? Disc,
    int? Year,
    bool HasMusicBrainzId,
    DateTimeOffset Added) : IQuestion;

/// <param name="Year">Of the release date as stated; null where there is none.</param>
public sealed record ReleaseSummary(Guid Id, string Title, string? Artist, int? Year, int TrackCount, int DiscCount);

public sealed record DiscOption(int Position, string? Title, int TrackCount, int FitCount);

/// <summary>The folder's files laid beside one disc of a release, in the folder's order.</summary>
/// <param name="FitCount">Of <paramref name="FileCount"/>, files within two seconds of their track.</param>
public sealed record FolderComparison(
    ReleaseSummary Release,
    int Disc,
    int FileCount,
    int FitCount,
    IReadOnlyList<DiscOption> Discs,
    IReadOnlyList<Seat> Seats);

/// <param name="Release">The MusicBrainz release.</param>
/// <param name="Disc">Of that release, from 1.</param>
/// <param name="LeftOut">Files, by id, that stay out of the filing: the person's answer to a length that does not fit.</param>
public sealed record FilingChoice(Guid Release, int Disc, IReadOnlyList<string> LeftOut);

public enum FilingRefusal
{
    UnknownRelease,
    UnknownDisc,
    UnknownFile,
    FilesWithoutTrack,
    MusicBrainzUnavailable,
    TagsRefused,
}

/// <summary>A request the folder cannot be filed by; the answer is not kept.</summary>
public sealed class FilingRefusedException(FilingRefusal refusal) : Exception(refusal.ToString())
{
    public FilingRefusal Refusal { get; } = refusal;
}

/// <summary>
/// Folders of music no album holds, over the whole library: a question is not scoped to an account's
/// folders. A person names the album, says it is not one, or skips for now. Naming one is kept as an answer
/// for the writer to carry out; nothing on disk changes here.
/// </summary>
public interface IUnidentifiedFolders
{
    Task<int> CountAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<UnidentifiedQuestion>> ListAsync(CancellationToken cancellationToken);

    Task<QueuePlace<UnidentifiedQuestion>?> FindAsync(string id, CancellationToken cancellationToken);

    /// <summary>
    /// Releases for the folder: those of <paramref name="text"/> as a person typed it (a release id too), else
    /// those its own tags name. Null where the folder is not open.
    /// </summary>
    Task<IReadOnlyList<MusicBrainzReleaseHit>?> SearchReleasesAsync(string id, string? text, CancellationToken cancellationToken);

    /// <summary>The folder beside a release; the disc is the best fitting where none is given. Null where the folder is not open.</summary>
    /// <exception cref="FilingRefusedException">The release or disc does not exist, or MusicBrainz could not be asked.</exception>
    Task<FolderComparison?> CompareAsync(string id, Guid releaseId, int? disc, CancellationToken cancellationToken);

    /// <summary>What filing would change. Null where the folder is not open.</summary>
    /// <exception cref="FilingRefusedException">As <see cref="CompareAsync"/>, or a file named to leave out is not the folder's.</exception>
    Task<FilingPlan?> PlanAsync(string id, FilingChoice choice, CancellationToken cancellationToken);

    /// <summary>Keeps the choice as the folder's answer. Null where the folder is not open.</summary>
    /// <exception cref="FilingRefusedException">As <see cref="PlanAsync"/>, or a file has no track and is not left out.</exception>
    Task<Answered?> FileAsync(string id, FilingChoice choice, CancellationToken cancellationToken);

    /// <summary>
    /// Carries out the kept answer: the files' tags and then the folder's place, as <see cref="IFolderFiling"/>
    /// does them, a dry run where the server may not change files. Null where the folder has no filing kept.
    /// </summary>
    /// <exception cref="FilingRefusedException">As <see cref="PlanAsync"/>, or MusicBrainz's release gives a tag no file can hold.</exception>
    /// <exception cref="Fonoteca.Library.Organise.FileManagerRefusedException">The folder's new place is taken.</exception>
    Task<FilingWriteResult?> WriteFiledAsync(string id, CancellationToken cancellationToken);

    /// <summary>The folder holds no album; it stays out of the queue while its files are these. Null where it is not open.</summary>
    Task<Answered?> RefuseAsync(string id, CancellationToken cancellationToken);

    /// <summary>Gives the next question and keeps nothing: the folder stays open. Null where it is not open.</summary>
    Task<Answered?> SkipAsync(string id, CancellationToken cancellationToken);
}
