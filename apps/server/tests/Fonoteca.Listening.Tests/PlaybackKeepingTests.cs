using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Plays;

namespace Fonoteca.Listening.Tests;

/// <summary>What reports add up to over time, in the rules and in the store that keeps them.</summary>
public sealed class PlaybackKeepingTests : IAsyncLifetime
{
    private static readonly TimeSpan Length = Minutes(3);

    private readonly Postgres _postgres;
    private TestListening _listening = null!;
    private TestClock _clock = null!;
    private Account _ann = null!;
    private IPlayHistory _history = null!;

    public PlaybackKeepingTests(Postgres postgres) => _postgres = postgres;

    public async ValueTask InitializeAsync()
    {
        _listening = await TestListening.CreateAsync(_postgres);
        _clock = _listening.Clock;
        _ann = await _listening.AddAccountAsync("ann");
        _history = _listening.Get<IPlayHistory>();
    }

    public async ValueTask DisposeAsync() => await _listening.DisposeAsync();

    [Theory]
    [InlineData(90, 180, true)]
    [InlineData(89, 180, false)]
    [InlineData(240, 1200, true)]
    [InlineData(239, 1200, false)]
    [InlineData(240, null, true)]
    [InlineData(239, null, false)]
    [InlineData(239, 0, false)]
    public void HalfASongOrFourMinutesIsAPlay(int position, int? length, bool isPlay) =>
        Assert.Equal(
            isPlay,
            PlaybackRules.IsPlay(
                TimeSpan.FromSeconds(position),
                length is { } seconds ? TimeSpan.FromSeconds(seconds) : null));

    [Fact]
    public async Task APlayingSongMovesAtItsSpeedAndStopsAtItsEnd()
    {
        await ReportAsync(PlaybackState.Playing, Minutes(1), rate: 2);

        _clock.Elapsed = TimeSpan.FromSeconds(30);
        Assert.Equal(Minutes(2), (await ListedAsync())!.Timeline!.Position);
        Assert.Equal(TestClock.Now, (await ListedAsync())!.Since);

        _clock.Elapsed = Minutes(5);
        Assert.Equal(Length, (await ListedAsync())!.Timeline!.Position);
    }

    [Theory]
    [InlineData(PlaybackState.Starting)]
    [InlineData(PlaybackState.Paused)]
    public async Task OnlyAPlayingSongMoves(PlaybackState state)
    {
        await ReportAsync(state, Minutes(1));
        _clock.Elapsed = Minutes(1);

        Assert.Equal(Minutes(1), (await ListedAsync())!.Timeline!.Position);
    }

    [Theory]
    [InlineData(43)]
    [InlineData(1001)]
    [InlineData(179999)]
    public async Task AReportedPositionComesBackToTheMillisecond(int milliseconds)
    {
        await ReportAsync(PlaybackState.Paused, TimeSpan.FromMilliseconds(milliseconds));

        Assert.Equal(milliseconds, (long)(await ListedAsync())!.Timeline!.Position.TotalMilliseconds);
    }

    [Fact]
    public void ASongOfNoLengthDoesNotHoldThePosition()
    {
        var timeline = new PlaybackTimeline(PlaybackState.Playing, Minutes(1), 1);

        Assert.Equal(Minutes(2), PlaybackRules.PositionAt(timeline, Minutes(1), TimeSpan.Zero));
    }

    [Fact]
    public void AMovedPositionIsExactToTheMillisecond()
    {
        var timeline = new PlaybackTimeline(PlaybackState.Playing, TimeSpan.Zero, 1);

        for (var milliseconds = 0; milliseconds < 10_000; milliseconds++)
        {
            var elapsed = TimeSpan.FromMilliseconds(milliseconds);
            Assert.Equal(elapsed, PlaybackRules.PositionAt(timeline, elapsed, Length));
        }
    }

    [Fact]
    public void AnEnormousSpeedStopsAtTheEnd()
    {
        var timeline = new PlaybackTimeline(PlaybackState.Playing, TimeSpan.Zero, double.MaxValue);

        Assert.Equal(Length, PlaybackRules.PositionAt(timeline, Minutes(1), Length));
        Assert.Equal(TimeSpan.FromDays(1), PlaybackRules.PositionAt(timeline, Minutes(1), songLength: null));
    }

    [Fact]
    public void AnUnknownLengthIsListedAsTenMinutes() =>
        Assert.Equal(
            Minutes(39),
            PlaybackRules.ListedFor(new(PlaybackState.Playing, Minutes(1), 1), songLength: null));

    [Fact]
    public async Task APlayIsDatedAtTheStop()
    {
        await ReportAsync(PlaybackState.Playing, TimeSpan.Zero);
        _clock.Elapsed = Minutes(2);

        await ReportAsync(PlaybackState.Stopped, Minutes(2));

        var tallies = await _history.GetTalliesAsync(_ann, TestContext.Current.CancellationToken);
        Assert.Equal(TestClock.Now + Minutes(2), tallies["so-1"].LastAt);
    }

    [Fact]
    public async Task APlayerKeepsItsIdFromReportToReport()
    {
        await ReportAsync(PlaybackState.Starting, TimeSpan.Zero);
        var first = (await ListedAsync())!.PlayerId;

        await ReportAsync(PlaybackState.Playing, Minutes(1));

        Assert.Equal(first, (await ListedAsync())!.PlayerId);
    }

    [Fact]
    public async Task AScrobbledStartIsListedForTheSongsLength()
    {
        await _history.StartPlayingAsync(_ann, "so-1", Length, "phone", TestContext.Current.CancellationToken);

        _clock.Elapsed = Length - TimeSpan.FromSeconds(1);
        Assert.NotNull(await ListedAsync());
        _clock.Elapsed = Length;
        Assert.Null(await ListedAsync());
    }

    [Theory]
    [InlineData(1, 1, 32)]
    [InlineData(1, 2, 31)]
    [InlineData(5, 1, 30)]
    [InlineData(0, 0.000001, 1440)]
    public async Task IsListedUntilHalfAnHourPastItsEnd(int position, double rate, int listedForMinutes)
    {
        await ReportAsync(PlaybackState.Playing, Minutes(position), rate);

        _clock.Elapsed = Minutes(listedForMinutes) - TimeSpan.FromSeconds(1);
        Assert.NotNull(await ListedAsync());
        _clock.Elapsed = Minutes(listedForMinutes);
        Assert.Null(await ListedAsync());
    }

    [Fact]
    public async Task AStopEndsTheListingAndCountsOnce()
    {
        await ReportAsync(PlaybackState.Starting, TimeSpan.Zero);
        await ReportAsync(PlaybackState.Stopped, Minutes(2));
        await ReportAsync(PlaybackState.Stopped, Minutes(2));

        Assert.Null(await ListedAsync());
        Assert.Equal(1, await PlaysAsync("so-1"));
        Assert.Equal(1, await PlaysAsync("al-1"));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task AStopThatIsNoPlayStillEndsTheListing(int position, bool isScrobbleIgnored)
    {
        await ReportAsync(PlaybackState.Playing, TimeSpan.Zero);
        await ReportAsync(PlaybackState.Stopped, Minutes(position), isScrobbleIgnored: isScrobbleIgnored);

        Assert.Null(await ListedAsync());
        Assert.Equal(0, await PlaysAsync("so-1"));
    }

    [Fact]
    public async Task AStopOfAnotherSongOrPlayerChangesNothing()
    {
        await ReportAsync(PlaybackState.Playing, TimeSpan.Zero);

        await ReportAsync(PlaybackState.Stopped, Minutes(2), songId: "so-2");
        await ReportAsync(PlaybackState.Stopped, Minutes(2), player: "other");

        Assert.Equal("so-1", (await ListedAsync())!.SongId);
        Assert.Equal(0, await PlaysAsync("so-1") + await PlaysAsync("so-2"));
    }

    [Fact]
    public async Task AStopAfterTheListingIsOverCountsNothing()
    {
        await ReportAsync(PlaybackState.Playing, TimeSpan.Zero);
        _clock.Elapsed = Minutes(33);

        await ReportAsync(PlaybackState.Stopped, Minutes(3));

        Assert.Equal(0, await PlaysAsync("so-1"));
    }

    [Fact]
    public async Task AStartingReportAfterAPlayingOneOfTheSameSongChangesNothing()
    {
        await ReportAsync(PlaybackState.Playing, Minutes(1));
        _clock.Elapsed = TimeSpan.FromSeconds(30);

        await ReportAsync(PlaybackState.Starting, TimeSpan.Zero);

        var listed = (await ListedAsync())!;
        Assert.Equal(PlaybackState.Playing, listed.Timeline!.State);
        Assert.Equal(Minutes(1) + TimeSpan.FromSeconds(30), listed.Timeline.Position);
        Assert.Equal(TestClock.Now, listed.Since);
    }

    [Fact]
    public async Task AStartingReportOfAnotherSongStillReplacesAPlayingOne()
    {
        await ReportAsync(PlaybackState.Playing, Minutes(1));

        await ReportAsync(PlaybackState.Starting, TimeSpan.Zero, songId: "so-2");

        Assert.Equal("so-2", (await ListedAsync())!.SongId);
    }

    [Fact]
    public void AStopRacingAPlayingReportOfTheSamePlayerStillCounts()
    {
        var clock = new RacingClock();
        var board = new PlayingBoard(clock);
        var playing = new PlaybackTimeline(PlaybackState.Playing, Minutes(1), 1);
        var stop = new PlaybackReport("so-1", "al-1", Length, "phone", new(PlaybackState.Stopped, Minutes(2), 1), false);
        board.List(_ann, "so-1", "phone", Length, Minutes(33), playing);
        var later = new PlaybackTimeline(PlaybackState.Playing, Minutes(2), 1);
        clock.OnNextRead = () => board.List(_ann, "so-1", "phone", Length, Minutes(33), later);

        Assert.True(board.TryEnd(_ann, stop));
        Assert.Empty(board.Now());
    }

    private sealed class RacingClock : TimeProvider
    {
        public Action? OnNextRead { get; set; }

        public override DateTimeOffset GetUtcNow()
        {
            var race = OnNextRead;
            OnNextRead = null;
            race?.Invoke();
            return TestClock.Now;
        }
    }

    private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);

    private Task ReportAsync(
        PlaybackState state,
        TimeSpan position,
        double rate = 1,
        bool isScrobbleIgnored = false,
        string songId = "so-1",
        string player = "phone") =>
        _history.ReportPlaybackAsync(
            _ann,
            new PlaybackReport(songId, "al-1", Length, player, new(state, position, rate), isScrobbleIgnored),
            TestContext.Current.CancellationToken);

    private async Task<PlayingNow?> ListedAsync() =>
        (await _history.GetPlayingNowAsync(TestContext.Current.CancellationToken)).SingleOrDefault();

    private async Task<long> PlaysAsync(string id) =>
        (await _history.GetTalliesAsync(_ann, TestContext.Current.CancellationToken)).GetValueOrDefault(id)?.Count ?? 0;
}
