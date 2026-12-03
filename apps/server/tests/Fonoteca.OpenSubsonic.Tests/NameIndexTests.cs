using Fonoteca.OpenSubsonic.Browsing;

namespace Fonoteca.OpenSubsonic.Tests;

public sealed class NameIndexTests
{
    [Theory]
    [InlineData("ABBA", "A")]
    [InlineData("abba", "A")]
    [InlineData("The Beatles", "B")]
    [InlineData("the beatles", "B")]
    [InlineData("Los Lobos", "L")]
    [InlineData("A Tribe Called Quest", "T")]
    [InlineData("Theatre of Hate", "T")]
    [InlineData("The", "T")]
    [InlineData("Édith Piaf", "E")]
    [InlineData("2Pac", "#")]
    [InlineData("!!!", "#")]
    [InlineData("", "#")]
    [InlineData("Кино", "К")]
    public void ANameGoesUnderItsFirstLetter(string name, string letter)
    {
        var group = Assert.Single(NameIndex.Group([name], item => item));

        Assert.Equal(letter, group.Key);
    }

    // Not InlineData: a lone surrogate does not survive being stored in an attribute.
    [Fact]
    public void ABrokenNameIsStillIndexed()
    {
        string[] names = ["\ud800bad", "bad\udc00", "b\ufffead"];

        var groups = NameIndex.Group(names, name => name).ToList();

        Assert.Equal(["#", "B"], groups.Select(group => group.Key));
        Assert.Equal(3, groups.Sum(group => group.Count()));
    }

    [Fact]
    public void GroupsAndNamesAreInOrder()
    {
        string[] names = ["Muse", "The Beatles", "Éliades", "Beach House", "Elbow", "{curly}"];

        var groups = NameIndex.Group(names, name => name).ToList();

        Assert.Equal(["#", "B", "E", "M"], groups.Select(group => group.Key));
        Assert.Equal(["Beach House", "The Beatles"], groups[1]);
        Assert.Equal(["Elbow", "Éliades"], groups[2]);
    }
}
