using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Identify.Recognition;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Tests;

public sealed class IdentifyPassTests(Postgres postgres)
{
    private const string RecordingId = "11111111-2222-3333-4444-555555555555";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Answer(double score) =>
        $$"""{"status":"ok","results":[{"id":"c","score":{{score.ToString(CultureInfo.InvariantCulture)}},"recordings":[{"id":"{{RecordingId}}","sources":9}]}]}""";

    /// <summary>A stand-in AcoustID on a free local port that counts what it is asked, with a stand-in fpcalc beside it.</summary>
    private sealed class FakeAcoustId : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly string _folder = Directory.CreateTempSubdirectory("fonoteca-fpcalc-").FullName;
        private int _requests;

        public FakeAcoustId(string answer)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Url = $"http://127.0.0.1:{port}/v2/";
            _listener.Prefixes.Add(Url);
            _listener.Start();
            _ = Task.Run(() => ServeAsync(answer));
        }

        public int Requests => Volatile.Read(ref _requests);

        public string Url { get; }

        /// <summary>A program that prints what fpcalc prints, or fails as it does on a file it cannot read.</summary>
        public string Fpcalc(bool works)
        {
            var path = Path.Combine(_folder, "fpcalc");
            File.WriteAllText(
                path,
                works ? "#!/bin/sh\necho '{\"duration\": 1.0, \"fingerprint\": \"AQAAfake\"}'\n" : "#!/bin/sh\nexit 3\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            return path;
        }

        public void Dispose()
        {
            _listener.Close();
            Directory.Delete(_folder, recursive: true);
        }

        private async Task ServeAsync(string answer)
        {
            while (_listener.IsListening)
            {
                try
                {
                    var context = await _listener.GetContextAsync();
                    Interlocked.Increment(ref _requests);
                    context.Response.ContentType = "application/json";
                    await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(answer));
                    context.Response.Close();
                }
                catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }
            }
        }
    }

    private async Task<TestLibrary> LibraryAsync(FakeAcoustId acoustId, bool fpcalcWorks = true, string? key = "key")
    {
        var library = await TestLibrary.CreateAsync(postgres);
        library.Options.AcoustIdUrl = acoustId.Url;
        library.Options.AcoustIdApiKey = key;
        library.Options.AcoustIdInterval = TimeSpan.Zero;
        library.Options.FpcalcPath = acoustId.Fpcalc(fpcalcWorks);
        library.Add(1, "Hurt/01 one.flac", 300, "title=One", "album=Hurt", "artist=Them");
        await library.ScanAsync();
        return library;
    }

    private static Task IdentifyAsync(TestLibrary library) =>
        ((IPassRunner)library.Get<LibraryIdentification>()).RunAsync(Cancel);

    private static async Task<List<IdentificationRow>> RowsAsync(TestLibrary library)
    {
        await using var context = await library.Get<IDbContextFactory<LibraryDbContext>>().CreateDbContextAsync(Cancel);
        return await context.Identification.AsNoTracking().ToListAsync(Cancel);
    }

    [Fact]
    public async Task AFileIsAskedAboutOnceAndItsAnswerKept()
    {
        using var acoustId = new FakeAcoustId(Answer(0.97));
        await using var library = await LibraryAsync(acoustId);

        await IdentifyAsync(library);
        await IdentifyAsync(library);

        var row = Assert.Single(await RowsAsync(library));
        Assert.Equal((IdentificationOutcome.Identified, RecordingId), (row.Outcome, row.RecordingId));
        Assert.Equal(1, acoustId.Requests);
        Assert.Contains(library.Told, told => told.Source == "Library.Identify");
    }

    [Fact]
    public async Task NoSuchRecordingIsAnAnswerAndIsNotAskedAgain()
    {
        using var acoustId = new FakeAcoustId("""{"status":"ok","results":[]}""");
        await using var library = await LibraryAsync(acoustId);

        await IdentifyAsync(library);
        await IdentifyAsync(library);

        var row = Assert.Single(await RowsAsync(library));
        Assert.Equal((IdentificationOutcome.NoMatch, null), (row.Outcome, row.RecordingId));
        Assert.Equal(1, acoustId.Requests);
    }

    [Fact]
    public async Task AFileFpcalcCannotReadIsMarkedAndNeverSentToAcoustId()
    {
        using var acoustId = new FakeAcoustId(Answer(0.97));
        await using var library = await LibraryAsync(acoustId, fpcalcWorks: false);

        await IdentifyAsync(library);

        Assert.Equal(IdentificationOutcome.Unfingerprintable, Assert.Single(await RowsAsync(library)).Outcome);
        Assert.Equal(0, acoustId.Requests);
    }

    [Fact]
    public async Task AMissingFpcalcStopsThePassAndMarksNoFile()
    {
        using var acoustId = new FakeAcoustId(Answer(0.97));
        await using var library = await LibraryAsync(acoustId);
        library.Options.FpcalcPath = "fpcalc-that-is-not-installed";

        await IdentifyAsync(library);

        Assert.Empty(await RowsAsync(library));
    }

    [Fact]
    public async Task NoApiKeyAsksNothingAndMarksNoFile()
    {
        using var acoustId = new FakeAcoustId(Answer(0.97));
        await using var library = await LibraryAsync(acoustId, key: null);

        await IdentifyAsync(library);

        Assert.Empty(await RowsAsync(library));
        Assert.Equal(0, acoustId.Requests);
    }

    [Fact]
    public async Task ARefusedLookupEndsThePassAndTheFileStaysPending()
    {
        using var acoustId = new FakeAcoustId("""{"status":"error","error":{"code":4,"message":"invalid API key"}}""");
        await using var library = await LibraryAsync(acoustId);

        await IdentifyAsync(library);

        Assert.Empty(await RowsAsync(library));
    }

    [Fact]
    public async Task AFileWhoseTagsNameItsRecordingIsNotAskedAbout()
    {
        using var acoustId = new FakeAcoustId(Answer(0.97));
        await using var library = await LibraryAsync(acoustId);
        library.Add(1, "Hurt/02 two.flac", 310, "title=Two", "album=Hurt", "artist=Them", "MUSICBRAINZ_TRACKID=" + RecordingId);
        await library.ScanAsync();

        await IdentifyAsync(library);

        Assert.Equal(1, acoustId.Requests);
    }

    [Fact]
    public async Task AFileThatChangedIsAskedAgain()
    {
        using var acoustId = new FakeAcoustId(Answer(0.97));
        await using var library = await LibraryAsync(acoustId);
        await IdentifyAsync(library);
        var file = Path.Combine(library.Root(1), "Hurt/01 one.flac");

        File.AppendAllText(file, "x");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        await library.ScanAsync();
        await IdentifyAsync(library);

        Assert.Equal(2, acoustId.Requests);
    }
}
