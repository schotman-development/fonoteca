using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.ListenBrainz;
using Fonoteca.Listening.Plays;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Listening.Tests;

public sealed class ListenBrainzTests(Postgres postgres)
{
    private const string Token = "token-of-ann";
    private const string Recording = "30d08f4c-d825-4ae1-b79c-44242cddd7c0";
    private const string OtherRecording = "98255a8c-017a-4bc7-8dd6-1fa36124572b";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ATokenListenBrainzDoesNotKnowLinksNothingAndAKnownOneIsKeptSealed()
    {
        var (listening, _, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        var links = listening.Get<IListenBrainzLinks>();

        Assert.Null(await links.LinkAsync(ann, "wrong", Cancel));
        Assert.Null(await links.FindAsync(ann, Cancel));

        Assert.Equal(new ListenBrainzLink("ann_lb"), await links.LinkAsync(ann, Token, Cancel));
        Assert.Equal(new ListenBrainzLink("ann_lb"), await links.FindAsync(ann, Cancel));
        Assert.DoesNotContain(Token, await StoredTokenAsync(listening), StringComparison.Ordinal);

        await links.UnlinkAsync(ann, Cancel);
        Assert.Null(await links.FindAsync(ann, Cancel));
    }

    [Fact]
    public async Task PlaysKeptAfterLinkingAreSentOnceInTheOrderTheyWereKept()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        var history = listening.Get<IPlayHistory>();
        await history.RecordAsync(ann, [new Play("old", "al-1", TestClock.Now.AddDays(-1))], Cancel);
        await listening.Get<IListenBrainzLinks>().LinkAsync(ann, Token, Cancel);

        await history.RecordAsync(
            ann,
            [new Play("so-1", "al-1", TestClock.Now), new Play("gone", null, TestClock.Now.AddMinutes(1)), new Play("so-2", "al-1", TestClock.Now.AddMinutes(2))],
            Cancel);
        await SendAsync(listening);

        var sent = Assert.Single(listenBrainz.Submissions);
        Assert.Equal("import", sent["listen_type"]!.GetValue<string>());
        var payload = sent["payload"]!.AsArray();
        Assert.Equal(2, payload.Count);
        Assert.Equal(TestClock.Now.ToUnixTimeSeconds(), payload[0]!["listened_at"]!.GetValue<long>());
        var metadata = payload[0]!["track_metadata"]!;
        Assert.Equal("Song one", metadata["track_name"]!.GetValue<string>());
        Assert.Equal("Band", metadata["artist_name"]!.GetValue<string>());
        Assert.Equal("Album", metadata["release_name"]!.GetValue<string>());
        Assert.Equal(Recording, metadata["additional_info"]!["recording_mbid"]!.GetValue<string>());
        Assert.Equal(200000, metadata["additional_info"]!["duration_ms"]!.GetValue<long>());
        Assert.Equal($"Token {Token}", listenBrainz.Authorizations.Last());

        await SendAsync(listening);
        Assert.Single(listenBrainz.Submissions);
    }

    [Fact]
    public async Task APlayWaitsForTheNextWakeWhereListenBrainzFailsAndIsDroppedWhereItRefuses()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IListenBrainzLinks>().LinkAsync(ann, Token, Cancel);
        var history = listening.Get<IPlayHistory>();

        listenBrainz.SubmitStatus = HttpStatusCode.ServiceUnavailable;
        await history.RecordAsync(ann, [new Play("so-1", null, TestClock.Now)], Cancel);
        await SendAsync(listening);
        listenBrainz.SubmitStatus = HttpStatusCode.OK;
        await SendAsync(listening);
        Assert.Equal(2, listenBrainz.Submissions.Count);

        listenBrainz.SubmitStatus = HttpStatusCode.BadRequest;
        await history.RecordAsync(ann, [new Play("so-2", null, TestClock.Now.AddMinutes(1))], Cancel);
        await SendAsync(listening);
        listenBrainz.SubmitStatus = HttpStatusCode.OK;
        await SendAsync(listening);
        Assert.Equal(3, listenBrainz.Submissions.Count);
    }

    [Fact]
    public async Task ARefusedBatchIsSentAgainOneListenAtATimeSoOnlyTheBadOneIsLost()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IListenBrainzLinks>().LinkAsync(ann, Token, Cancel);
        listenBrainz.RefusedTrack = "Song one";
        await listening.Get<IPlayHistory>().RecordAsync(
            ann,
            [new Play("so-1", null, TestClock.Now), new Play("so-2", null, TestClock.Now.AddMinutes(1))],
            Cancel);

        await SendAsync(listening);
        await SendAsync(listening);

        var accepted = Assert.Single(listenBrainz.Accepted);
        Assert.Equal("Song two", accepted["payload"]![0]!["track_metadata"]!["track_name"]!.GetValue<string>());
    }

    [Fact]
    public async Task AFailureAmidAOneByOneResendDoesNotSendTheListensAlreadyAcceptedAgain()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IListenBrainzLinks>().LinkAsync(ann, Token, Cancel);
        listenBrainz.RefusesBatches = true;
        listenBrainz.UnavailableTrack = "Song two";
        await listening.Get<IPlayHistory>().RecordAsync(
            ann,
            [new Play("so-1", null, TestClock.Now), new Play("so-2", null, TestClock.Now.AddMinutes(1))],
            Cancel);

        await SendAsync(listening);
        listenBrainz.UnavailableTrack = null;
        await SendAsync(listening);

        var names = listenBrainz.Accepted.Select(body => body["payload"]![0]!["track_metadata"]!["track_name"]!.GetValue<string>());
        Assert.Equal(["Song one", "Song two"], names);
    }

    [Fact]
    public async Task APlayKeptAfterALaterOneWasSentIsStillSent()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IListenBrainzLinks>().LinkAsync(ann, Token, Cancel);
        var history = listening.Get<IPlayHistory>();

        await history.RecordAsync(ann, [new Play("so-2", null, TestClock.Now.AddMinutes(5))], Cancel);
        await SendAsync(listening);
        await history.RecordAsync(ann, [new Play("so-1", null, TestClock.Now)], Cancel);
        await SendAsync(listening);

        Assert.Equal(2, listenBrainz.Accepted.Count);
    }

    [Fact]
    public async Task ListensOfTheSameSecondAsAFullPagesOldestAreNotSkipped()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IListenBrainzLinks>().LinkAsync(ann, Token, Cancel);
        listenBrainz.Listens = Enumerable.Range(0, 999)
            .Select(minute => Listen(TestClock.Now.AddMinutes(-minute), Recording))
            .Append(Listen(TestClock.Now.AddMinutes(-999), Recording))
            .Append(Listen(TestClock.Now.AddMinutes(-999), OtherRecording))
            .ToList();

        var result = await listening.Get<IListenBrainzImport>().ImportAsync(ann, Cancel);

        Assert.Equal(1001, result!.PlaysAdded);
    }

    [Fact]
    public async Task ASongJustStartedIsSentAsPlayingNowOnceHoweverOftenItIsReported()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IListenBrainzLinks>().LinkAsync(ann, Token, Cancel);
        var history = listening.Get<IPlayHistory>();

        await history.StartPlayingAsync(ann, "so-1", null, "phone", Cancel);
        await history.StartPlayingAsync(ann, "so-1", null, "phone", Cancel);
        await SendAsync(listening);
        await SendAsync(listening);

        var sent = Assert.Single(listenBrainz.Submissions);
        Assert.Equal("playing_now", sent["listen_type"]!.GetValue<string>());
        var only = Assert.Single(sent["payload"]!.AsArray())!;
        Assert.Null(only["listened_at"]);
        Assert.Equal("Song one", only["track_metadata"]!["track_name"]!.GetValue<string>());
    }

    [Fact]
    public async Task ListensAndLovesOfSongsTheLibraryHoldsComeInOnceAndAreNeverSentBack()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        var history = listening.Get<IPlayHistory>();
        var links = listening.Get<IListenBrainzLinks>();
        await links.LinkAsync(ann, Token, Cancel);

        // Heard here and sent already, so it comes back from ListenBrainz as a listen of the same second.
        await history.RecordAsync(ann, [new Play("so-1", "al-1", TestClock.Now.AddMilliseconds(400))], Cancel);
        await SendAsync(listening);
        Assert.Single(listenBrainz.Submissions);
        listenBrainz.Submissions.Clear();
        listenBrainz.Listens =
        [
            Listen(TestClock.Now.AddHours(1), Recording),
            Listen(TestClock.Now, Recording),
            Listen(TestClock.Now.AddHours(-1), OtherRecording),
            Listen(TestClock.Now.AddHours(-2), "11111111-1111-1111-1111-111111111111"),
            Listen(TestClock.Now.AddHours(-3), null),
        ];
        listenBrainz.Loved = [Recording, "22222222-2222-2222-2222-222222222222"];

        var result = await listening.Get<IListenBrainzImport>().ImportAsync(ann, Cancel);

        Assert.Equal(new ListenBrainzImportResult(5, 2, 2, 1), result);
        var tallies = await history.GetTalliesAsync(ann, Cancel);
        Assert.Equal(2, tallies["so-1"].Count);
        Assert.Equal(1, tallies["so-2"].Count);
        Assert.Equal(3, tallies["al-1"].Count);
        Assert.Equal(["so-1"], (await listening.Get<IHearts>().GetHeartedAsync(ann, Cancel)).Select(heart => heart.Id));

        Assert.Equal(new ListenBrainzImportResult(5, 0, 2, 1), await listening.Get<IListenBrainzImport>().ImportAsync(ann, Cancel));
        await SendAsync(listening);
        Assert.Empty(listenBrainz.Submissions);
    }

    [Fact]
    public async Task ListensAreReadPageByPageUntilAShortPage()
    {
        var (listening, listenBrainz, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IListenBrainzLinks>().LinkAsync(ann, Token, Cancel);
        listenBrainz.Listens = Enumerable.Range(0, 1003)
            .Select(minute => Listen(TestClock.Now.AddMinutes(-minute), Recording))
            .ToList();

        var result = await listening.Get<IListenBrainzImport>().ImportAsync(ann, Cancel);

        // The oldest of the first page is read again, for its second's other listens.
        Assert.Equal(1004, result!.ListensRead);
        Assert.Equal(1003, result.PlaysAdded);
        Assert.Equal(2, listenBrainz.ListensRequests.Count);
        Assert.Contains($"max_ts={TestClock.Now.AddMinutes(-999).AddSeconds(1).ToUnixTimeSeconds()}", listenBrainz.ListensRequests[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAccountWithoutALinkImportsNothing()
    {
        var (listening, _, _) = await CreateAsync();
        await using var _1 = listening;
        var ann = await listening.AddAccountAsync("ann");

        Assert.Null(await listening.Get<IListenBrainzImport>().ImportAsync(ann, Cancel));
    }

    private async Task<(TestListening Listening, FakeListenBrainz ListenBrainz, FakeTracks Tracks)> CreateAsync()
    {
        var listenBrainz = new FakeListenBrainz();
        var tracks = new FakeTracks();
        var listening = await TestListening.CreateAsync(
            postgres,
            configure: services => services
                .AddSingleton(new ListenBrainzClient(listenBrainz, new Uri("https://listenbrainz.test/")))
                .AddSingleton<IListenedTracks>(tracks));
        return (listening, listenBrainz, tracks);
    }

    private static Task SendAsync(TestListening listening) =>
        ((ListenBrainzRelay)listening.Get<IListenBrainzRelay>()).SendAllAsync(Cancel);

    private static JsonObject Listen(DateTimeOffset at, string? recording) =>
        new()
        {
            ["listened_at"] = at.ToUnixTimeSeconds(),
            ["track_metadata"] = recording is null
                ? new JsonObject()
                : new JsonObject { ["mbid_mapping"] = new JsonObject { ["recording_mbid"] = recording } },
        };

    private static async Task<string> StoredTokenAsync(TestListening listening)
    {
        await using var connection = new Npgsql.NpgsqlConnection(listening.Database);
        await connection.OpenAsync(Cancel);
        await using var command = new Npgsql.NpgsqlCommand("SELECT \"Token\" FROM listening.listenbrainz_links", connection);
        return Encoding.Latin1.GetString((byte[])(await command.ExecuteScalarAsync(Cancel))!);
    }

    private sealed class FakeTracks : IListenedTracks
    {
        private static readonly Dictionary<string, ListenedTrack> Known = new()
        {
            ["so-1"] = new("Song one", "Band", "Album", Recording, TimeSpan.FromMilliseconds(200000)),
            ["so-2"] = new("Song two", "Band", "Album", OtherRecording, null),
        };

        public Task<IReadOnlyDictionary<string, ListenedTrack>> FindTracksAsync(
            IReadOnlyList<string> songIds,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, ListenedTrack>>(
                songIds.Where(Known.ContainsKey).ToDictionary(id => id, id => Known[id]));

        // The recording is on two songs; the first added is so-1.
        public Task<IReadOnlyDictionary<string, ListenedSong>> FindSongsAsync(
            IReadOnlyList<string> recordingIds,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, ListenedSong>>(
                new Dictionary<string, ListenedSong>
                {
                    [Recording] = new("so-1", "al-1"),
                    [OtherRecording] = new("so-2", "al-1"),
                }.Where(song => recordingIds.Contains(song.Key)).ToDictionary());
    }

    /// <summary>A ListenBrainz that keeps what it is sent and answers from what a test set.</summary>
    private sealed class FakeListenBrainz : HttpMessageHandler
    {
        public List<JsonObject> Submissions { get; } = [];
        public List<JsonObject> Accepted { get; } = [];
        public string? RefusedTrack { get; set; }
        public bool RefusesBatches { get; set; }
        public string? UnavailableTrack { get; set; }
        public List<string> Authorizations { get; } = [];
        public List<string> ListensRequests { get; } = [];
        public HttpStatusCode SubmitStatus { get; set; } = HttpStatusCode.OK;
        public List<JsonObject> Listens { get; set; } = [];
        public List<string> Loved { get; set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Authorizations.Add(request.Headers.Authorization?.ToString() ?? "");
            var target = request.RequestUri!.PathAndQuery;
            if (request.Method == HttpMethod.Post)
            {
                var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
                Submissions.Add(body);
                if (RefusedTrack is not null
                    && body["payload"]!.AsArray().Any(listen => listen!["track_metadata"]!["track_name"]!.GetValue<string>() == RefusedTrack))
                {
                    return Answer(HttpStatusCode.BadRequest, new JsonObject { ["status"] = "error" });
                }

                var listens = body["payload"]!.AsArray();
                if (RefusesBatches && listens.Count > 1)
                {
                    return Answer(HttpStatusCode.BadRequest, new JsonObject { ["status"] = "error" });
                }

                if (listens.Any(listen => listen!["track_metadata"]!["track_name"]!.GetValue<string>() == UnavailableTrack))
                {
                    return Answer(HttpStatusCode.ServiceUnavailable, new JsonObject { ["status"] = "error" });
                }

                Accepted.Add(body);
                return Answer(SubmitStatus, new JsonObject { ["status"] = "ok" });
            }

            if (target.StartsWith("/1/validate-token", StringComparison.Ordinal))
            {
                var isKnown = request.Headers.Authorization?.Parameter == Token;
                return Answer(
                    HttpStatusCode.OK,
                    isKnown
                        ? new JsonObject { ["valid"] = true, ["user_name"] = "ann_lb" }
                        : new JsonObject { ["valid"] = false });
            }

            if (target.Contains("/listens", StringComparison.Ordinal))
            {
                ListensRequests.Add(target);
                var before = target.Contains("max_ts=", StringComparison.Ordinal)
                    ? long.Parse(target[(target.IndexOf("max_ts=", StringComparison.Ordinal) + 7)..], CultureInfo.InvariantCulture)
                    : long.MaxValue;
                var page = Listens
                    .Where(listen => listen["listened_at"]!.GetValue<long>() < before)
                    .OrderByDescending(listen => listen["listened_at"]!.GetValue<long>())
                    .Take(ListenBrainzClient.PageSize)
                    .Select(listen => (JsonNode)JsonNode.Parse(listen.ToJsonString())!)
                    .ToArray();
                return Answer(HttpStatusCode.OK, new JsonObject { ["payload"] = new JsonObject { ["listens"] = new JsonArray(page) } });
            }

            var offset = int.Parse(target[(target.IndexOf("offset=", StringComparison.Ordinal) + 7)..], CultureInfo.InvariantCulture);
            var feedback = Loved
                .Skip(offset)
                .Take(ListenBrainzClient.PageSize)
                .Select(recording => (JsonNode)new JsonObject { ["recording_mbid"] = recording, ["score"] = 1 })
                .ToArray();
            return Answer(HttpStatusCode.OK, new JsonObject { ["feedback"] = new JsonArray(feedback) });
        }

        private static HttpResponseMessage Answer(HttpStatusCode status, JsonObject body) =>
            new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}
