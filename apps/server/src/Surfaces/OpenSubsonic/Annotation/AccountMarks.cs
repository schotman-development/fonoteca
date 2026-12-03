using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Plays;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Annotation;

/// <summary>What the caller has hearted, rated and played, for the payloads that say so.</summary>
// ponytail: reads all of the account's marks for each request; ask by id when a history makes that slow.
internal sealed class AccountMarks
{
    private readonly Dictionary<string, DateTimeOffset> _heartedAt;
    private readonly IReadOnlyDictionary<string, int> _ratings;
    private readonly IReadOnlyDictionary<string, PlayTally> _tallies;
    private readonly Dictionary<string, string> _albumByFolder = [];

    private AccountMarks(
        Dictionary<string, DateTimeOffset> heartedAt,
        IReadOnlyDictionary<string, int> ratings,
        IReadOnlyDictionary<string, PlayTally> tallies)
    {
        _heartedAt = heartedAt;
        _ratings = ratings;
        _tallies = tallies;
    }

    public static async Task<AccountMarks> ReadAsync(SubsonicCall call)
    {
        var hearts = await call.Services.GetRequiredService<IHearts>()
            .GetHeartedAsync(call.Account, call.CancellationToken)
            .ConfigureAwait(false);
        var ratings = await call.Services.GetRequiredService<IRatings>()
            .GetRatingsAsync(call.Account, call.CancellationToken)
            .ConfigureAwait(false);
        var tallies = await call.Services.GetRequiredService<IPlayHistory>()
            .GetTalliesAsync(call.Account, call.CancellationToken)
            .ConfigureAwait(false);
        return new AccountMarks(hearts.ToDictionary(heart => heart.Id, heart => heart.At), ratings, tallies);
    }

    /// <summary>Lets the folder views show an album's marks on the album's folder.</summary>
    public async Task IncludeAlbumFoldersAsync(SubsonicCall call, IEnumerable<string> folderIds)
    {
        var asked = folderIds.ToList();
        if (asked.Count == 0)
        {
            return;
        }

        var query = new AlbumQuery(new AlbumSelection.Among(asked), call.Scope) { ForFolderViews = true };
        var albums = await call.Services.GetRequiredService<ILibraryLists>()
            .GetAlbumsAsync(query, call.CancellationToken)
            .ConfigureAwait(false);
        foreach (var album in albums.Where(album => album.Folder is not null))
        {
            _albumByFolder[album.Folder!.Id] = album.Id;
        }
    }

    public ItemMarks Of(string id) =>
        _albumByFolder.TryGetValue(id, out var albumId) ? Of(albumId, id) : Read(id);

    /// <summary>An album's marks; a heart or rating left on its folder counts where it has none.</summary>
    public ItemMarks OfAlbum(AlbumSummary album) =>
        album.Folder is { } folder ? Of(album.Id, folder.Id) : Read(album.Id);

    private ItemMarks Of(string albumId, string folderId)
    {
        var album = Read(albumId);
        var folder = Read(folderId);
        return album with
        {
            Starred = album.Starred ?? folder.Starred,
            UserRating = album.UserRating ?? folder.UserRating,
        };
    }

    private ItemMarks Read(string id)
    {
        var tally = _tallies.GetValueOrDefault(id);
        return new ItemMarks(
            _heartedAt.TryGetValue(id, out var at) ? at : null,
            _ratings.TryGetValue(id, out var rating) ? rating : null,
            tally?.Count,
            tally?.LastAt);
    }
}

/// <summary>Null where there is nothing to say, and the field is left out.</summary>
internal sealed record ItemMarks(DateTimeOffset? Starred, int? UserRating, long? PlayCount, DateTimeOffset? Played);
