using Fonoteca.Download.Contract;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fonoteca.Provider.YouTube.Tests;

public sealed class YouTubeDownloadsTests : IDisposable
{
    private const string AlbumId = "MPREb_91ZQ8xSb1dq";
    private const string FirstTrack = "zP960y28QGk";
    private const string RefusedTrack = "qrDq3PfdTgw";

    private readonly string root = Directory.CreateTempSubdirectory("fonoteca-youtube-test").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string FakeYtDlp()
    {
        var album = Path.Combine(root, "album.json");
        File.WriteAllText(album, YouTubeAlbumsTests.Recorded("album.json"));

        var script = Path.Combine(root, "yt-dlp");
        File.WriteAllText(
            script,
            $$"""
            #!/bin/sh
            case "$*" in
              *--version*) echo 2099.01.01; exit 0 ;;
              *-J*) cat '{{album}}'; exit 0 ;;
            esac
            case "$*" in
              *{{RefusedTrack}}*) echo "ERROR: [youtube] {{RefusedTrack}}: Video unavailable" >&2; exit 1 ;;
            esac
            while [ $# -gt 0 ]; do [ "$1" = "-o" ] && out="$2"; shift; done
            file="${out%.%(ext)s}.opus"
            printf 'audio' > "$file"
            echo "$file"
            """);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        return script;
    }

    private YouTubeDownloads Downloads(string ytDlp)
    {
        var settings = new YouTubeSettings { YtDlpPath = ytDlp, WorkPath = Path.Combine(root, "work"), TrackDelayMs = 0 };
        var runner = new YtDlp(settings);

        return new YouTubeDownloads(runner, new YouTubeCatalogue(runner, settings, new MemoryCache(new MemoryCacheOptions())), settings, NullLogger<YouTubeDownloads>.Instance);
    }

    private static async Task<DownloadStatusBody> Settled(YouTubeDownloads downloads, string id)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var status = downloads.Status(id)!;

            if (status.State != DownloadStates.Preparing) return status;

            await Task.Delay(100);
        }

        throw new TimeoutException("The download never settled.");
    }

    [Fact]
    public async Task ATrackYouTubeRefusesFailsWithItsReasonAndTheOthersStillArrive()
    {
        var downloads = Downloads(FakeYtDlp());

        var id = await downloads.StartAsync(new StartDownloadBody(AlbumId, [FirstTrack, RefusedTrack]), CancellationToken.None);
        var status = await Settled(downloads, id!);

        Assert.Equal(DownloadStates.Ready, status.State);
        Assert.Equal(TrackStates.Ready, status.Tracks.Single(track => track.Id == FirstTrack).State);
        Assert.Equal("opus", status.Tracks.Single(track => track.Id == FirstTrack).Extension);
        Assert.Contains("Video unavailable", status.Tracks.Single(track => track.Id == RefusedTrack).Reason, StringComparison.Ordinal);
        Assert.True(downloads.Track(id!, FirstTrack)!.Exists);
        Assert.Null(downloads.Track(id!, RefusedTrack));
    }

    [Fact]
    public async Task ADownloadWhoseEveryTrackFailedIsFailed()
    {
        var downloads = Downloads(FakeYtDlp());

        var id = await downloads.StartAsync(new StartDownloadBody(AlbumId, [RefusedTrack]), CancellationToken.None);

        Assert.Equal(DownloadStates.Failed, (await Settled(downloads, id!)).State);
    }

    [Fact]
    public async Task AMissingYtDlpIsUnavailableAndStartsNothing()
    {
        var downloads = Downloads(Path.Combine(root, "no-such-binary"));

        await Assert.ThrowsAsync<YtDlpUnavailableException>(() =>
            downloads.StartAsync(new StartDownloadBody(AlbumId, [FirstTrack]), CancellationToken.None));

        Assert.False(Directory.Exists(Path.Combine(root, "work")));
    }

    [Fact]
    public async Task APreparingDownloadWithNobodyWorkingOnItIsStartedAgain()
    {
        var downloads = Downloads(FakeYtDlp());
        var id = Guid.NewGuid().ToString("N");

        Directory.CreateDirectory(Path.Combine(root, "work", id));
        File.WriteAllText(
            Path.Combine(root, "work", id, "request.json"),
            $$"""{"albumId":"{{AlbumId}}","tracks":[{"id":"{{FirstTrack}}","available":true}]}""");

        Assert.Equal(DownloadStates.Ready, (await Settled(downloads, id)).State);
    }

    [Theory]
    [InlineData("../../etc")]
    [InlineData("not-a-download-id")]
    public void AnIdThatIsNotOneOursIsUnknown(string id)
    {
        var downloads = Downloads(FakeYtDlp());

        Assert.Null(downloads.Status(id));
        Assert.Null(downloads.Track(id, FirstTrack));
    }

    [Fact]
    public async Task ForgettingRemovesTheFilesAndAPathLikeTrackIdReachesNothing()
    {
        var downloads = Downloads(FakeYtDlp());
        var id = await downloads.StartAsync(new StartDownloadBody(AlbumId, [FirstTrack]), CancellationToken.None);

        await Settled(downloads, id!);

        Assert.Null(downloads.Track(id!, "../request"));

        downloads.Forget(id!);

        Assert.False(Directory.Exists(Path.Combine(root, "work", id!)));
        Assert.Null(downloads.Status(id!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("FLAC")]
    [InlineData("../../etc/passwd")]
    public async Task AMarkerThatNamesNoSaneExtensionIsNotAnAnswerAndTheTrackIsFetchedAgain(string marker)
    {
        var downloads = Downloads(FakeYtDlp());
        var id = await downloads.StartAsync(new StartDownloadBody(AlbumId, [FirstTrack]), CancellationToken.None);

        await Settled(downloads, id!);
        File.WriteAllText(Path.Combine(root, "work", id!, FirstTrack + ".done"), marker);

        Assert.Null(downloads.Track(id!, FirstTrack));
        Assert.DoesNotContain(downloads.Status(id!)!.Tracks, track => track.State == TrackStates.Ready);

        var status = await Settled(downloads, id!);

        Assert.Equal("opus", status.Tracks.Single().Extension);
        Assert.NotNull(downloads.Track(id!, FirstTrack));
    }

    [Fact]
    public async Task ADoneMarkerWhoseAudioIsGoneIsFetchedAgain()
    {
        var downloads = Downloads(FakeYtDlp());
        var id = await downloads.StartAsync(new StartDownloadBody(AlbumId, [FirstTrack]), CancellationToken.None);

        await Settled(downloads, id!);
        File.Delete(Path.Combine(root, "work", id!, FirstTrack + ".opus"));

        Assert.Null(downloads.Track(id!, FirstTrack));
        Assert.True((await Settled(downloads, id!)).Tracks.Single().SizeBytes > 0);
    }

    [Fact]
    public void ARequestFileThatIsNotOursIsNoDownload()
    {
        var downloads = Downloads(FakeYtDlp());
        var id = Guid.NewGuid().ToString("N");

        Directory.CreateDirectory(Path.Combine(root, "work", id));
        File.WriteAllText(Path.Combine(root, "work", id, "request.json"), "{}");

        Assert.Null(downloads.Status(id));
    }

    [Fact]
    public async Task OnlyADownloadNothingHasWrittenToForAWeekIsSweptAway()
    {
        var downloads = Downloads(FakeYtDlp());
        var old = DateTime.UtcNow.AddDays(-8);
        var work = Path.Combine(root, "work");

        string Planted(string id, bool freshFile)
        {
            var directory = Directory.CreateDirectory(Path.Combine(work, id)).FullName;
            File.WriteAllText(Path.Combine(directory, "request.json"), "{}");
            File.SetLastWriteTimeUtc(Path.Combine(directory, "request.json"), freshFile ? DateTime.UtcNow : old);
            Directory.SetLastWriteTimeUtc(directory, old);

            return directory;
        }

        var stale = Planted(new string('a', 32), freshFile: false);
        var touched = Planted(new string('b', 32), freshFile: true);

        downloads.SweepAbandoned();

        Assert.False(Directory.Exists(stale));
        Assert.True(Directory.Exists(touched));
        await Task.CompletedTask;
    }
}
