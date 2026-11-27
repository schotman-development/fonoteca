using Fonoteca.Domain.Catalogue;

namespace Fonoteca.Domain.Tests;

public sealed class SmartPlaylistWireTests
{
    private const string Everything = """
        {"match":"any","rules":[
          {"field":"genre","operator":"contains","value":"jazz"},
          {"field":"year","operator":"between","value":[1955,1965]},
          {"field":"samplingRate","operator":"greaterThan","value":44100},
          {"field":"added","operator":"inTheLast","value":{"amount":2,"unit":"weeks"}},
          {"field":"lastPlayed","operator":"never"},
          {"field":"favourite","operator":"is","value":false},
          {"match":"all","rules":[{"field":"rating","operator":"is","value":5},{"field":"added","operator":"before","value":"2020-01-31"}]}
        ],"sort":{"by":"lastPlayed","descending":false},"limit":200}
        """;

    [Fact]
    public void ARulesDocumentComesBackAsItWasSent()
    {
        var parsed = SmartPlaylistWire.Parse(Everything);

        Assert.Null(parsed.Problem);
        Assert.Equal(
            System.Text.Json.Nodes.JsonNode.Parse(Everything)!.ToJsonString(),
            System.Text.Json.Nodes.JsonNode.Parse(SmartPlaylistWire.Describe(parsed.Criteria!)!)!.ToJsonString());
    }

    [Fact]
    public void AnyIsSortedDescendingOnlyWhenTheClientSaysSo()
    {
        var oldestFirst = SmartPlaylistWire.Parse("""{"match":"all","rules":[{"field":"year","operator":"is","value":1999}],"sort":{"by":"added","descending":false}}""");
        var newestFirst = SmartPlaylistWire.Parse("""{"match":"all","rules":[{"field":"year","operator":"is","value":1999}],"sort":{"by":"added","descending":true}}""");

        Assert.True(oldestFirst.Criteria!.Reverse);
        Assert.False(newestFirst.Criteria!.Reverse);
        Assert.Equal(SmartPlaylistWire.DefaultLimit, oldestFirst.Criteria.Limit);
    }

    [Theory]
    [InlineData("""{"match":"all","rules":[]}""", "A smart playlist needs at least one rule.")]
    [InlineData("""{"match":"all","rules":[{"field":"year","operator":"is","value":1},{"field":"year","operator":"equals","value":1}]}""", "Rule 2: unknown operator \"equals\" for field \"year\".")]
    [InlineData("""{"match":"all","rules":[{"field":"mood","operator":"is","value":"calm"}]}""", "Rule 1: this server holds no moods, so \"mood\" cannot be asked.")]
    [InlineData("""{"match":"all","rules":[{"field":"colour","operator":"is","value":"red"}]}""", "Rule 1: unknown field \"colour\".")]
    [InlineData("""{"match":"all","rules":[{"field":"year","operator":"is","value":"1999"}]}""", "Rule 1: \"year\" takes a number.")]
    [InlineData("""{"match":"all","rules":[{"field":"added","operator":"never"}]}""", "Rule 1: unknown operator \"never\" for field \"added\".")]
    [InlineData("""{"match":"all","rules":[{"field":"year","operator":"is","value":1}],"limit":5001}""", "`limit` is a whole number from 1 to 5000.")]
    [InlineData("""{"match":"all","rules":[{"match":"any","rules":[]}]}""", "Rule 1: a group needs at least one rule.")]
    public void AWrongDocumentIsRefusedInTheClientsOwnTerms(string json, string problem) =>
        Assert.Equal(problem, SmartPlaylistWire.Parse(json).Problem);

    [Fact]
    public void GroupsNestFourLevelsAndNoFurther()
    {
        const string leaf = """{"field":"year","operator":"is","value":1}""";
        static string Nest(int levels) => levels == 1
            ? $$"""{"match":"all","rules":[{{leaf}}]}"""
            : $$"""{"match":"all","rules":[{{Nest(levels - 1)}}]}""";

        Assert.Null(SmartPlaylistWire.Parse(Nest(4)).Problem);
        Assert.NotNull(SmartPlaylistWire.Parse(Nest(5)).Problem);
    }

    [Fact]
    public void FiftyConditionsAreTheMost()
    {
        static string Conditions(int count) =>
            $$"""{"match":"all","rules":[{{string.Join(',', Enumerable.Repeat("""{"field":"year","operator":"is","value":1}""", count))}}]}""";

        Assert.Null(SmartPlaylistWire.Parse(Conditions(50)).Problem);
        Assert.NotNull(SmartPlaylistWire.Parse(Conditions(51)).Problem);
    }

    [Fact]
    public void RulesTheWireHasNoWordForAreNotDescribed()
    {
        var webOnly = new SmartCriteria(
            new SmartRule(SmartMatch.All, [new SmartRule(null, null, SmartField.Codec, SmartOperator.Is, "flac", null)], null, null, null, null),
            SmartSort.Added,
            false,
            100);

        Assert.Null(SmartPlaylistWire.Describe(webOnly));
        Assert.Null(SmartPlaylistWire.Describe(webOnly with { Rules = webOnly.Rules, Limit = null }));
    }
}
