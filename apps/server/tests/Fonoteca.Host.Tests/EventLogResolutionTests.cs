using Fonoteca.Activity;
using Fonoteca.Kernel.Events;
using Fonoteca.Library;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Host.Tests;

public sealed class EventLogResolutionTests
{
    private const string UnusedConnection = "Host=localhost;Database=unused";

    // The Library's undo is built on the log and the log finds undoers: a cycle that hung the host at start.
    [Fact]
    public async Task The_event_log_is_built_although_the_librarys_undo_is_built_on_it()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddActivity(UnusedConnection);
        services.AddLibrary(new LibraryOptions(), UnusedConnection);
        using var provider = services.BuildServiceProvider();

        var log = await Task.Run(() => provider.GetRequiredService<IEventLog>())
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.NotNull(log);
    }
}
