using Fonoteca.Kernel.Events;

namespace Fonoteca.Host;

/// <summary>Every module's events in one list.</summary>
internal sealed class EventsFromModules(IEnumerable<IEventSource> sources) : IEvents
{
    public async Task<IReadOnlyList<LibraryEvent>> GetRecentAsync(int count, CancellationToken cancellationToken)
    {
        var lists = new List<IReadOnlyList<LibraryEvent>>();
        foreach (var source in sources)
        {
            lists.Add(await source.GetRecentAsync(count, cancellationToken).ConfigureAwait(false));
        }

        return LibraryEvent.Newest(lists, count);
    }
}
