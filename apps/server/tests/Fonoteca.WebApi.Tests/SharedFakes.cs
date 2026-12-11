using Fonoteca.Kernel.Facts;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Kernel.NeedsYou;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Transcoding;

namespace Fonoteca.WebApi.Tests;

internal sealed class FakePasses : IPasses
{
    public Task<FlowStatus> GetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(PassFlow.Build([new JobProgress("Scan", JobState.Running, ItemsDone: 40)]));

    public Task<bool> CancelAsync(string pass, CancellationToken cancellationToken) => Task.FromResult(false);
}

internal sealed class FakeNeedsYou : INeedsYou
{
    public Task<NeedsYouCounts> CountAsync(CancellationToken cancellationToken) =>
        Task.FromResult(NeedsYouCounts.Sum([new(NeedKind.Unidentified, 14), new(NeedKind.Duplicates, 4)]));
}

internal sealed class FakeSystemFacts : ISystemFacts
{
    public Task<SystemFacts> GetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new SystemFacts(true, [new("qobuz", false)]));
}

/// <summary>One song, "so-1", in a file of ten bytes, and one cover, "al-1"; it remembers the scope it was asked in.</summary>
internal sealed class FakeMedia : IMediaFiles
{
    public static readonly byte[] Bytes = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

    public MusicScope? ScopeAsked { get; private set; }

    public int? SizeAsked { get; private set; }

    public string Path { get; } = System.IO.Path.GetTempFileName();

    public int BitRateKbps { get; set; } = 900;

    public Task<SongFile?> FindSongFileAsync(string songId, MusicScope scope, CancellationToken cancellationToken)
    {
        ScopeAsked = scope;
        File.WriteAllBytes(Path, Bytes);
        return Task.FromResult<SongFile?>(songId == "so-1" ? new SongFile(Path, "flac", "audio/flac", BitRateKbps) : null);
    }

    public Task<CoverImage?> FindCoverAsync(string coverId, int? size, MusicScope scope, CancellationToken cancellationToken)
    {
        ScopeAsked = scope;
        SizeAsked = size;
        return Task.FromResult<CoverImage?>(coverId == "al-1" ? new CoverImage(WebApiUnderTest.Png, "image/png", DateTimeOffset.UnixEpoch) : null);
    }

    public Task<SongLyrics?> FindLyricsAsync(string? artist, string? title, MusicScope scope, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<LyricsTrack>?> FindSongLyricsAsync(string songId, MusicScope scope, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class FakeTranscoder : ITranscoder
{
    public static readonly byte[] Output = [9, 9, 9];

    public TranscodeRequest? Asked { get; private set; }

    public Task<Stream> OpenAsync(TranscodeRequest request, CancellationToken cancellationToken)
    {
        Asked = request;
        return Task.FromResult<Stream>(new MemoryStream(Output));
    }
}

/// <summary>Two days of events, one undoable; it remembers what it was asked and how.</summary>
internal sealed class FakeActivity : Fonoteca.Kernel.Events.IActivity
{
    public Fonoteca.Kernel.Events.ActivityQuery? Asked { get; private set; }

    public string? Undone { get; private set; }

    public Fonoteca.Kernel.Events.ActivityUndoResult UndoResult { get; set; } = Fonoteca.Kernel.Events.ActivityUndoResult.Undone;

    public Task<Fonoteca.Kernel.Events.ActivityPage> GetPageAsync(Fonoteca.Kernel.Events.ActivityQuery query, CancellationToken cancellationToken)
    {
        Asked = query;
        var at = new DateTimeOffset(2026, 12, 10, 14, 2, 0, TimeSpan.Zero);
        var filed = new Fonoteca.Kernel.Events.LibraryEvent(
            "e1", at, "Filed it", new Dictionary<string, long> { ["files"] = 2 },
            new(Fonoteca.Kernel.Events.FollowUpKind.Undo, ["7"]), null, "Library");
        return Task.FromResult(new Fonoteca.Kernel.Events.ActivityPage([new(new DateOnly(2026, 12, 10), [filed])], at));
    }

    public Task<Fonoteca.Kernel.Events.ActivityUndo> UndoAsync(string eventId, CancellationToken cancellationToken)
    {
        Undone = eventId;
        return Task.FromResult(new Fonoteca.Kernel.Events.ActivityUndo(UndoResult, "a place is taken"));
    }

    public Task<DateTimeOffset?> GetLastAsync(string source, CancellationToken cancellationToken) => Task.FromResult<DateTimeOffset?>(null);
}

/// <summary>A flow that answers as told and remembers the step it was asked to start.</summary>
internal sealed class FakeFlow : IFlow
{
    public FlowStart Answer { get; set; } = FlowStart.Started;

    public bool WasStarted { get; private set; }

    public string? StartedStep { get; private set; }

    public Task<FlowView> GetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new FlowView(
            PassFlow.Build([new JobProgress("Scan", JobState.Finished)]), false, new DateTimeOffset(2026, 12, 9, 3, 42, 0, TimeSpan.Zero), false, true));

    public Task<FlowStart> StartAsync(string? pass, CancellationToken cancellationToken)
    {
        WasStarted = true;
        StartedStep = pass;
        return Task.FromResult(Answer);
    }
}
