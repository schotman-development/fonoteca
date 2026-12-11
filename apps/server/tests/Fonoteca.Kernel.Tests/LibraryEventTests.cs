using Fonoteca.Kernel.Events;

namespace Fonoteca.Kernel.Tests;

public sealed class LibraryEventTests
{
    private static LibraryEvent At(int minute) =>
        new($"e{minute}", DateTimeOffset.UnixEpoch.AddMinutes(minute), "Did it", new Dictionary<string, long>());

    [Fact]
    public void TheNewestComeFirstAcrossSourcesAndAreCutAtTheCount()
    {
        var newest = LibraryEvent.Newest([[At(1), At(5)], [At(3), At(9)]], 3);

        Assert.Equal(["e9", "e5", "e3"], newest.Select(each => each.Id));
    }
}
