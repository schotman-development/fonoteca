using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Statistics;

/// <summary>What the library holds, counted for Home.</summary>
public interface ILibraryStatistics
{
    Task<LibraryFigures> GetAsync(MusicScope scope, CancellationToken cancellationToken);
}

/// <summary>
/// Albums are the albums the tags name; a folder of songs with no album tag is in <see cref="UntaggedFolders"/>
/// and in no other count but <see cref="Songs"/> and <see cref="Bytes"/>, which are every file. A song is
/// counted once however many copies there are, its bytes as many times as it lies on disk.
/// <see cref="Quality"/> sorts every album by its worst file and so adds up to <see cref="Albums"/>.
/// </summary>
public sealed record LibraryFigures(
    int AlbumArtists,
    int Albums,
    int Songs,
    int Works,
    int Composers,
    long Bytes,
    int UntaggedFolders,
    QualitySplit Quality,
    LibraryHealth Health);

public sealed record QualitySplit(int HiRes, int CdQuality, int Lossy);

/// <summary>How many of <paramref name="Total"/> albums have what the check asks for.</summary>
public sealed record HealthCount(int Passing, int Total);

/// <param name="MusicBrainz">A MusicBrainz release id in the tags.</param>
/// <param name="TagsComplete">A genre and a label both.</param>
/// <param name="Cover">A cover image in the album's folder or in a file of it.</param>
public sealed record LibraryHealth(HealthCount MusicBrainz, HealthCount TagsComplete, HealthCount Cover);
