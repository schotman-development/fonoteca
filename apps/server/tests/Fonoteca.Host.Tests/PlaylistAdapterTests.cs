using Fonoteca.Acquisition.Upgrade;
using Fonoteca.Acquisition.Wanted;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Playlists;
using Fonoteca.Listening.Playlists;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Host.Tests;

public sealed class PlaylistAdapterTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private sealed class FilesStandIn : ILibraryPlaylists
    {
        public PlaylistRecord Record { get; set; } = Make("pl-Mix", null, false, SmartRules.Everything, "so-1", "missing:../gone.mp3");

        public PlaylistChange? Applied { get; private set; }

        public string? CreatedFor { get; private set; }

        public static PlaylistRecord Make(string id, string? owner, bool isPrivate, SmartRules? rules, params string[] keys) =>
            new(
                new PlaylistSummary(id, "Mix", "Playlists/Mix.m3u8", rules is not null, 1, TimeSpan.Zero, 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], null, owner, !isPrivate),
                [.. keys.Select(key => new PlaylistLine(key, key, null, null, null, null))],
                rules,
                true);

        public Task<IReadOnlyList<PlaylistRecord>> GetAllAsync(MusicScope scope, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlaylistRecord>>([Record]);

        public Task<PlaylistRecord?> FindAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken) =>
            Task.FromResult<PlaylistRecord?>(playlistId == Record.Summary.Id ? Record : null);

        public Task<PlaylistRecord> CreateAsync(string name, string? owner, bool isPrivate, CancellationToken cancellationToken)
        {
            CreatedFor = $"{owner}:{isPrivate}";
            Record = Make("pl-" + name, owner, isPrivate, null);
            return Task.FromResult(Record);
        }

        public async Task<PlaylistRecord?> ChangeAsync(string playlistId, MusicScope scope, Func<PlaylistRecord, Task<PlaylistChange>> change, CancellationToken cancellationToken)
        {
            if (playlistId != Record.Summary.Id)
            {
                return null;
            }

            Applied = await change(Record).ConfigureAwait(false);
            if (Applied.Keys is { } keys)
            {
                Record = Make(Record.Summary.Id, Record.Summary.Owner, !Record.Summary.IsPublic, Record.Rules, [.. keys]);
            }

            return Record;
        }

        public Task<bool> DeleteAsync(string playlistId, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<SmartPreview> PreviewAsync(SmartRules rules, MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SmartSaveResult> CreateSmartAsync(string name, SmartRules rules, string? owner, MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SmartSaveResult?> SaveRulesAsync(string playlistId, SmartRules rules, MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<SmartField>> GetSmartFieldsAsync(MusicScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public async Task APlaylistFileIsSeenAsOneNoAccountMadeWithItsMissingLinesAsKeys()
    {
        var adapter = new PlaylistsInFiles(new FilesStandIn());

        var playlist = Assert.Single(await adapter.GetAllAsync(Cancel));

        Assert.Equal(("", true), (playlist.Owner, playlist.IsPublic));
        Assert.Equal(["so-1", "missing:../gone.mp3"], playlist.SongIds);
        Assert.True(playlist.IsOwnedBy("ann") && playlist.IsVisibleTo("bo"));
    }

    [Fact]
    public async Task APlaylistMadeHereIsPrivateToItsAccount()
    {
        var files = new FilesStandIn();

        var made = await new PlaylistsInFiles(files).AddAsync("ann", "Mine", ["so-1"], Cancel);

        Assert.Equal("ann:True", files.CreatedFor);
        Assert.Equal(("ann", false), (made.Owner, made.IsPublic));
        Assert.Equal(["so-1"], made.SongIds);
        Assert.False(made.IsVisibleTo("bo"));
    }

    [Fact]
    public async Task OnlyWhatAChangeTouchesIsHandedOnSoASmartPlaylistCanBeRenamed()
    {
        var files = new FilesStandIn();

        await new PlaylistsInFiles(files).ChangeAsync("pl-Mix", current => Task.FromResult(current with { Name = "Renamed" }), Cancel);
        Assert.Equal(("Renamed", null, null, null), (files.Applied!.Name, files.Applied.Keys, files.Applied.Comment, files.Applied.IsPublic));

        await new PlaylistsInFiles(files).ChangeAsync("pl-Mix", current => Task.FromResult(current with { SongIds = [.. current.SongIds, "so-2"], IsPublic = false }), Cancel);
        Assert.Equal((null, false), (files.Applied.Name, files.Applied.IsPublic));
        Assert.Equal(["so-1", "missing:../gone.mp3", "so-2"], files.Applied.Keys);

        Assert.Null(await new PlaylistsInFiles(files).ChangeAsync("pl-none", current => Task.FromResult(current), Cancel));
    }

    private sealed class WantedStandIn(params WantedAlbum[] albums) : IWanted
    {
        public Task<WantedList> GetAsync(string accountId, CancellationToken cancellationToken) =>
            Task.FromResult(new WantedList([.. albums], [], [], null));

        public Task RefreshAsync(string accountId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<WantOutcome> WantAsync(string accountId, NewWant want, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> UnwantAsync(string accountId, string artist, string title, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> DismissAsync(string accountId, string artist, string title, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> RestoreAsync(string accountId, string artist, string title, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<WantedOfferDetail?> FindOfferAsync(string providerId, string albumId, string? heldAlbumId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public async Task OnlyUpgradesOfTheAlbumsAskedAboutAreOfferedAndTheBestOfferWins()
    {
        var upgrade = new WantedAlbum(
            "Ann",
            "One",
            null,
            [
                new WantedOffer("a", "cd", 10, null, new OfferedQuality(true, 16, 44100), "FLAC 16/44.1"),
                new WantedOffer("b", "hires", 10, null, new OfferedQuality(true, 24, 96000), "FLAC 24/96"),
            ],
            WantedReason.Upgrade,
            Upgrade: new WantedUpgrade("al-1", "MP3 320", "FLAC 24/96"));
        var otherUpgrade = upgrade with { Upgrade = new WantedUpgrade("al-2", "MP3 320", "FLAC 24/96") };
        var missing = upgrade with { Reason = WantedReason.Missing, Upgrade = null };
        var adapter = new BetterQualityFromAcquisition(new WantedStandIn(upgrade, otherUpgrade, missing));

        var offers = await adapter.FindAsync("account", ["al-1"], Cancel);

        Assert.Equal(new BetterQualityOffer("al-1", "b", "hires", "FLAC 24/96"), Assert.Single(offers));
    }
}
