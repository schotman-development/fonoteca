using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Works;

namespace Fonoteca.WebApi.Tests;

/// <summary>Knows one work, "wk-1", and one composer, "ar-1"; a test sees what the endpoint asked for.</summary>
internal sealed class FakeWorks : ILibraryWorks, ILibraryComposers
{
    public WorkListQuery? WorkQuery { get; private set; }

    public ComposerListQuery? ComposerQuery { get; private set; }

    private static WorkListEntry Work() =>
        new() { Id = "wk-1", Title = "Kingfish Suite", Kind = "Suite", Writers = ["Randy Newman"], Covers = [], RecordingCount = 2 };

    private static ComposerListEntry Composer() => new("ar-1", "Randy Newman", 1, 1, false);

    public Task<Page<WorkListEntry>> GetListAsync(WorkListQuery query, CancellationToken cancellationToken)
    {
        WorkQuery = query;
        return Task.FromResult(new Page<WorkListEntry>([Work()], 1));
    }

    Task<WorkRecord?> ILibraryWorks.FindAsync(string workId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(workId == "wk-1"
            ? new WorkRecord(
                Work(),
                [new WorkCredit("Composer", "Randy Newman")],
                [new WorkRecording { SongId = "so-1", Title = "Kingfish", Format = "FLAC", HasCover = false }])
            : null);

    public Task<Page<ComposerListEntry>> GetListAsync(ComposerListQuery query, CancellationToken cancellationToken)
    {
        ComposerQuery = query;
        return Task.FromResult(new Page<ComposerListEntry>([Composer()], 1));
    }

    Task<ComposerRecord?> ILibraryComposers.FindAsync(string composerId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(composerId == "ar-1" ? new ComposerRecord(Composer(), [Work()], []) : null);
}
