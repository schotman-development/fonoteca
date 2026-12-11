using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fonoteca.Library.Playlists;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SmartMatch
{
    All,
    Any,
}

/// <param name="Field">One of <see cref="SmartFields.All"/>.</param>
/// <param name="Operator">One of <see cref="SmartOperators"/> the field offers.</param>
/// <param name="Values">Several for the "any of" operators, one for the others.</param>
public sealed record SmartCondition(string Field, string Operator, IReadOnlyList<string> Values);

/// <summary>A group holds where all of its conditions and groups, or any of them, hold.</summary>
public sealed record SmartGroup(
    SmartMatch Match,
    IReadOnlyList<SmartCondition> Conditions,
    IReadOnlyList<SmartGroup> Groups);

/// <summary>
/// The rules of a smart playlist: which songs, in which order, how many. A random order is fixed by
/// <paramref name="Seed"/>, so the playlist reads the same each time until its rules change.
/// </summary>
/// <param name="Order">One of <see cref="SmartOrders"/>.</param>
/// <param name="Limit">Null for no limit.</param>
public sealed record SmartRules(SmartGroup Where, string Order, int? Limit, int Seed)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static SmartRules Everything { get; } = new(new SmartGroup(SmartMatch.All, [], []), SmartOrders.Title, null, 0);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>The rules a file states, or null where its text is not rules: a smart playlist whose rules a person broke is not made up.</summary>
    public static SmartRules? FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<SmartRules>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public static class SmartOrders
{
    public const string Random = "random";
    public const string Title = "title";
    public const string Artist = "artist";
    public const string Album = "album";
    public const string Year = "year";
    public const string Newest = "newest";
    public const string Oldest = "oldest";

    public static IReadOnlyList<string> All { get; } = [Random, Title, Artist, Album, Year, Newest, Oldest];
}

public static class SmartOperators
{
    public const string Is = "is";
    public const string IsNot = "isNot";
    public const string Contains = "contains";
    public const string DoesNotContain = "doesNotContain";
    public const string IsAnyOf = "isAnyOf";
    public const string IsNoneOf = "isNoneOf";
    public const string AtLeast = "atLeast";
    public const string AtMost = "atMost";
    public const string InTheLast = "inTheLast";
}
