using Fonoteca.Kernel.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Activity.Tests;

internal sealed class ManualTime(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset now = start;

    public override DateTimeOffset GetUtcNow() => now;

    public void Set(DateTimeOffset at) => now = at;
}

internal sealed class StandInUndo(string source, UndoAnswer answer) : IEventUndo
{
    public string Source { get; } = source;
    public List<string> Asked { get; } = [];

    public Task<UndoAnswer> UndoAsync(LibraryEvent libraryEvent, CancellationToken cancellationToken)
    {
        Asked.Add(libraryEvent.Id);
        return Task.FromResult(answer);
    }
}

public sealed class ActivityTests(Postgres postgres)
{
    private static readonly IReadOnlyDictionary<string, long> NoCounts = new Dictionary<string, long>();
    private static readonly DateTimeOffset Noon = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private sealed record Setup(IEventLog Log, IActivity Activity, ManualTime Time, IEventSource Source);

    private async Task<Setup> StartAsync(params IEventUndo[] undoers)
    {
        var time = new ManualTime(Noon);
        var services = new ServiceCollection().AddActivity(postgres.NewDatabase()).AddSingleton<TimeProvider>(time);
        foreach (var undo in undoers)
        {
            services.AddSingleton(undo);
        }

        var provider = services.BuildServiceProvider();
        await provider.MigrateActivityAsync();
        return new Setup(
            provider.GetRequiredService<IEventLog>(),
            provider.GetRequiredService<IActivity>(),
            time,
            provider.GetRequiredService<IEventSource>());
    }

    private static Task AppendAsync(Setup setup, DateTimeOffset at, string sentence, FollowUp? followUp = null, EventScope? scope = null, string source = "Test")
    {
        setup.Time.Set(at);
        return setup.Log.AppendAsync(new NewEvent(source, sentence, NoCounts, followUp, scope), CancellationToken.None);
    }

    [Fact]
    public async Task APageIsWholeDaysNewestFirstAndTheCursorLeadsToTheOlderOnes()
    {
        var setup = await StartAsync();
        await AppendAsync(setup, Noon.AddDays(-2).AddHours(1), "older one");
        await AppendAsync(setup, Noon.AddDays(-2).AddHours(3), "older two");
        await AppendAsync(setup, Noon.AddDays(-1), "yesterday");
        await AppendAsync(setup, Noon, "today");

        var first = await setup.Activity.GetPageAsync(new ActivityQuery(null, 2, 0, null), CancellationToken.None);

        Assert.Equal([new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 9)], first.Days.Select(day => day.Date));
        Assert.Equal(["today"], first.Days[0].Events.Select(each => each.Sentence));
        Assert.NotNull(first.Next);
        var second = await setup.Activity.GetPageAsync(new ActivityQuery(first.Next, 2, 0, null), CancellationToken.None);
        Assert.Equal(["older two", "older one"], second.Days.Single().Events.Select(each => each.Sentence));
        Assert.Null(second.Next);
    }

    [Fact]
    public async Task TheReadersOffsetDecidesWhereADayBegins()
    {
        var setup = await StartAsync();
        await AppendAsync(setup, new DateTimeOffset(2026, 12, 10, 23, 30, 0, TimeSpan.Zero), "late");
        await AppendAsync(setup, new DateTimeOffset(2026, 12, 10, 21, 30, 0, TimeSpan.Zero), "evening");

        var utc = await setup.Activity.GetPageAsync(new ActivityQuery(null, 5, 0, null), CancellationToken.None);
        var ahead = await setup.Activity.GetPageAsync(new ActivityQuery(null, 5, 120, null), CancellationToken.None);

        Assert.Single(utc.Days);
        Assert.Equal([new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 10)], ahead.Days.Select(day => day.Date));
    }

    [Fact]
    public async Task AScopeListsOnlyTheEventsAboutThatAlbum()
    {
        var setup = await StartAsync();
        await AppendAsync(setup, Noon, "about a", scope: new EventScope(EventScopeKind.Album, "al-a"));
        await AppendAsync(setup, Noon.AddMinutes(1), "about b", scope: new EventScope(EventScopeKind.Album, "al-b"));
        await AppendAsync(setup, Noon.AddMinutes(2), "about a folder", scope: new EventScope(EventScopeKind.Folder, "al-a"));

        var page = await setup.Activity.GetPageAsync(
            new ActivityQuery(null, 5, 0, new EventScope(EventScopeKind.Album, "al-a")), CancellationToken.None);

        Assert.Equal(["about a"], page.Days.Single().Events.Select(each => each.Sentence));
    }

    [Fact]
    public async Task UndoingStepsTheChangeBackOnceAndThenOffersNoUndo()
    {
        var undo = new StandInUndo("Library", new UndoAnswer(UndoOutcome.Undone));
        var setup = await StartAsync(undo);
        await AppendAsync(setup, Noon, "Filed it", new FollowUp(FollowUpKind.Undo, ["7"]), source: "Library");
        var id = (await setup.Source.GetRecentAsync(1, CancellationToken.None)).Single().Id;

        var first = await setup.Activity.UndoAsync(id, CancellationToken.None);
        var again = await setup.Activity.UndoAsync(id, CancellationToken.None);
        var listed = (await setup.Source.GetRecentAsync(1, CancellationToken.None)).Single();

        Assert.Equal(ActivityUndoResult.Undone, first.Result);
        Assert.Equal(ActivityUndoResult.AlreadyUndone, again.Result);
        Assert.Equal([id], undo.Asked);
        Assert.Null(listed.FollowUp);
    }

    [Fact]
    public async Task ARefusedUndoLeavesTheEventUndoable()
    {
        var undo = new StandInUndo("Library", new UndoAnswer(UndoOutcome.Refused, "a place is taken"));
        var setup = await StartAsync(undo);
        await AppendAsync(setup, Noon, "Filed it", new FollowUp(FollowUpKind.Undo, ["7"]), source: "Library");
        var id = (await setup.Source.GetRecentAsync(1, CancellationToken.None)).Single().Id;

        var result = await setup.Activity.UndoAsync(id, CancellationToken.None);

        Assert.Equal(new ActivityUndo(ActivityUndoResult.Refused, "a place is taken"), result);
        Assert.NotNull((await setup.Source.GetRecentAsync(1, CancellationToken.None)).Single().FollowUp);
    }

    [Fact]
    public async Task OnlyAnEventThatOffersUndoAndHasAnUndoerCanBeUndone()
    {
        var setup = await StartAsync();
        await AppendAsync(setup, Noon, "Showed", new FollowUp(FollowUpKind.Show, ["1"]));
        await AppendAsync(setup, Noon.AddMinutes(1), "Undoable by nobody", new FollowUp(FollowUpKind.Undo, ["2"]), source: "Gone");
        var recent = await setup.Source.GetRecentAsync(2, CancellationToken.None);

        Assert.Equal(ActivityUndoResult.NotUndoable, (await setup.Activity.UndoAsync(recent[1].Id, CancellationToken.None)).Result);
        Assert.Equal(ActivityUndoResult.NotUndoable, (await setup.Activity.UndoAsync(recent[0].Id, CancellationToken.None)).Result);
        Assert.Equal(ActivityUndoResult.NotFound, (await setup.Activity.UndoAsync("nope", CancellationToken.None)).Result);
    }

    [Fact]
    public async Task TheLastEventOfASourceIsFoundByItsSource()
    {
        var setup = await StartAsync();
        await AppendAsync(setup, Noon, "ran", source: "Flow");
        await AppendAsync(setup, Noon.AddHours(1), "other", source: "Other");

        Assert.Equal(Noon, await setup.Activity.GetLastAsync("Flow", CancellationToken.None));
        Assert.Null(await setup.Activity.GetLastAsync("Nobody", CancellationToken.None));
    }
}
