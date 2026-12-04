using Fonoteca.Library.Browsing;
using Fonoteca.Library.Insights;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>
/// Everything about <c>ar-1</c> and <c>al-1</c>, nothing about <c>ar-bare</c>, and three similar
/// artists: one with a folder, one without and one the library does not hold.
/// </summary>
internal sealed class SampleInsights : ILibraryInsights
{
    private static readonly Song Taxman = new()
    {
        Id = "so-1",
        Title = "Taxman",
        Added = SampleLibrary.Changed,
        Path = "taxman.flac",
        Size = 1,
        Suffix = "flac",
        ContentType = "audio/flac",
    };

    private static readonly ArtistInsight Beatles = new()
    {
        Biography = "Four of them.",
        MusicBrainzId = "mb-artist",
        ExternalUrl = "https://example.org/beatles",
        CoverId = "al-1",
        SimilarArtists =
        [
            new("The Kinks")
            {
                Artist = new ArtistSummary { Id = "ar-3", Name = "The Kinks", AlbumCount = 2 },
                Folder = new Folder { Id = "fo-9", Name = "Kinks", Added = SampleLibrary.Changed },
            },
            new("Wings") { Artist = new ArtistSummary { Id = "ar-4", Name = "Wings", AlbumCount = 1 } },
            new("Badfinger"),
        ],
    };

    /// <summary>What was asked, in the order asked.</summary>
    public List<object> Queries { get; } = [];

    /// <summary>The scope of each call, in the order asked.</summary>
    public List<MusicScope> AskedScopes { get; } = [];

    public Task<ArtistInsight?> FindArtistInsightAsync(
        string id,
        SimilarArtistQuery query,
        CancellationToken cancellationToken)
    {
        Queries.Add(query);
        AskedScopes.Add(query.Scope);
        return Task.FromResult(id switch { "ar-1" => Beatles, "ar-bare" => new ArtistInsight(), _ => null });
    }

    public Task<AlbumInsight?> FindAlbumInsightAsync(string id, MusicScope scope, CancellationToken cancellationToken)
    {
        AskedScopes.Add(scope);
        return Task.FromResult(id == "al-1"
            ? new AlbumInsight
            {
                Notes = "Seventh.",
                MusicBrainzId = "mb-album",
                ExternalUrl = "https://example.org/revolver",
                CoverId = "al-1",
            }
            : null);
    }

    public Task<IReadOnlyList<Song>?> FindSimilarSongsAsync(
        string id,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        Queries.Add(count);
        AskedScopes.Add(scope);
        return Task.FromResult<IReadOnlyList<Song>?>(id == "ar-1" ? [Taxman] : null);
    }

    public Task<IReadOnlyList<Song>> GetTopSongsByArtistIdAsync(
        string artistId,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        Queries.Add((artistId, count));
        AskedScopes.Add(scope);
        return Task.FromResult<IReadOnlyList<Song>>(artistId == "ar-1" ? [Taxman] : []);
    }

    public Task<IReadOnlyList<Song>> GetTopSongsAsync(
        string artistName,
        int count,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        Queries.Add((artistName, count));
        AskedScopes.Add(scope);
        return Task.FromResult<IReadOnlyList<Song>>(artistName == "The Beatles" ? [Taxman] : []);
    }
}
