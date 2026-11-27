using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fonoteca.Domain.Catalogue;

/// <summary>
/// The rules of a smart playlist as Subsonic clients write them: the JSON of
/// the <c>fonotecaSmartPlaylists</c> extension, and the
/// <see cref="SmartCriteria"/> they come to.
/// </summary>
/// <remarks>
/// <b>A translation, not a second rule engine.</b> The wire names twenty
/// fields and a handful of questions; the catalogue's own rules (<see
/// cref="SmartRules"/>) ask far more, so a client's rules become
/// <see cref="SmartCriteria"/> and every query, sort and limit is the
/// catalogue's. Going back, the rules a client can say are described and any
/// others are not (<see cref="Describe"/> answers null): a playlist made on the
/// web with a field the wire has no word for is still served, with its songs,
/// but says no rules a client could edit and mistake for all of them.
///
/// Version 1 is a flat list and version 2 lets a rule be a group of rules; one
/// parser takes both, since every version 1 document is a version 2 one.
/// <b>Where the wire and the catalogue differ</b>: <c>limit</c> is 500 when
/// left out, where the catalogue's is every song; <c>samplingRate</c> is in
/// hertz and the catalogue's in kilohertz; <c>mood</c> is refused, because the
/// catalogue holds no moods; text is compared without regard to case but not
/// to accents.
/// </remarks>
public static class SmartPlaylistWire
{
    /// <summary>The limit of a playlist that names none.</summary>
    public const int DefaultLimit = 500;

    public const int MostLimit = 5000;

    /// <summary>Levels of groups, the top one counting as the first.</summary>
    public const int MostDepth = 4;

    public const int MostConditions = 50;

    /// <summary>What a set of rules came to: the rules, or why not.</summary>
    public sealed record Parsed(SmartCriteria? Criteria, string? Problem)
    {
        public static Parsed Refused(string problem) => new(null, problem);
    }

    private enum Kind
    {
        Text,
        Number,
        Date,
        Flag,
    }

    private sealed record Field(string Name, SmartField Catalogue, Kind Kind, double ToCatalogue = 1);

    private sealed record Operator(string Name, SmartOperator Catalogue, Kind Kind);

    private sealed record Order(string Name, SmartField Catalogue, bool NewestFirst);

    private static readonly Field[] Fields =
    [
        new("title", SmartField.Title, Kind.Text),
        new("artist", SmartField.Artist, Kind.Text),
        new("albumArtist", SmartField.AlbumArtist, Kind.Text),
        new("album", SmartField.Album, Kind.Text),
        new("genre", SmartField.Genre, Kind.Text),
        new("composer", SmartField.Composer, Kind.Text),
        new("tag", SmartField.Tag, Kind.Text),
        new("format", SmartField.Format, Kind.Text),
        new("year", SmartField.Year, Kind.Number),
        new("playCount", SmartField.Plays, Kind.Number),
        new("rating", SmartField.Rating, Kind.Number),
        new("duration", SmartField.Length, Kind.Number),
        new("bpm", SmartField.Bpm, Kind.Number),
        new("bitRate", SmartField.Bitrate, Kind.Number),
        new("bitDepth", SmartField.BitDepth, Kind.Number),
        new("samplingRate", SmartField.SampleRate, Kind.Number, ToCatalogue: 0.001),
        new("added", SmartField.Added, Kind.Date),
        new("lastPlayed", SmartField.Played, Kind.Date),
        new("favourite", SmartField.Loved, Kind.Flag),
    ];

    /// <summary>The operators of each kind, by their wire names.</summary>
    private static readonly Operator[] Operators =
    [
        new("is", SmartOperator.Is, Kind.Text),
        new("isNot", SmartOperator.IsNot, Kind.Text),
        new("contains", SmartOperator.Contains, Kind.Text),
        new("notContains", SmartOperator.DoesNotContain, Kind.Text),
        new("startsWith", SmartOperator.StartsWith, Kind.Text),
        new("is", SmartOperator.Is, Kind.Number),
        new("isNot", SmartOperator.IsNot, Kind.Number),
        new("greaterThan", SmartOperator.GreaterThan, Kind.Number),
        new("lessThan", SmartOperator.LessThan, Kind.Number),
        new("between", SmartOperator.Between, Kind.Number),
        new("inTheLast", SmartOperator.InTheLast, Kind.Date),
        new("notInTheLast", SmartOperator.NotInTheLast, Kind.Date),
        new("before", SmartOperator.Before, Kind.Date),
        new("after", SmartOperator.After, Kind.Date),
        new("never", SmartOperator.IsEmpty, Kind.Date),
        new("is", SmartOperator.IsTrue, Kind.Flag),
    ];

    /// <summary>The orders a client names, and the field each is.</summary>
    private static readonly Order[] Sorts =
    [
        new("title", SmartField.Title, false),
        new("artist", SmartField.Artist, false),
        new("album", SmartField.Album, false),
        new("year", SmartField.Year, false),
        new("playCount", SmartField.Plays, false),
        new("lastPlayed", SmartField.Played, true),
        new("added", SmartField.Added, true),
        new("rating", SmartField.Rating, false),
        new("duration", SmartField.Length, false),
    ];

    private const string RandomSort = "random";

    private static readonly JsonSerializerOptions Compact = new() { WriteIndented = false };

    /// <summary>The rules a client sent, as the catalogue's; or the first thing wrong with them, worded for the client.</summary>
    public static Parsed Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Parsed.Refused("`rules` is missing.");

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return Parsed.Refused("`rules` is not JSON.");
        }

        using (document)
        {
            var parser = new Parser();
            var criteria = parser.Root(document.RootElement);

            return parser.Problem is { } problem
                ? Parsed.Refused(problem)
                : Checked(criteria!);
        }
    }

    /// <summary>The catalogue has the last word, so a rule it would refuse never gets stored.</summary>
    private static Parsed Checked(SmartCriteria criteria) =>
        SmartRules.Problems(criteria) is [{ } first, ..] ? Parsed.Refused(first) : new Parsed(criteria, null);

    private sealed class Parser
    {
        private int _conditions;

        /// <summary>The first thing wrong; once set, nothing after it is read.</summary>
        public string? Problem { get; private set; }

        public SmartCriteria? Root(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                Refuse("The rules are an object with `match` and `rules`.");
                return null;
            }

            if (Unknown(root, "the rules", "match", "rules", "sort", "limit") is { } stray)
            {
                Refuse(stray);
                return null;
            }

            var group = Group(root, "", depth: 1);
            var (sort, reverse, sortField) = OrderOf(root);
            var limit = Limit(root);

            return Problem is not null
                ? null
                : new SmartCriteria(group!, sort, reverse, limit, sortField);
        }

        private SmartRule? Group(JsonElement element, string path, int depth)
        {
            if (!element.TryGetProperty("match", out var matchElement)
                || matchElement.ValueKind != JsonValueKind.String
                || matchElement.GetString() is not ("all" or "any"))
            {
                return Refuse($"{Name(path)}`match` is \"all\" or \"any\".");
            }

            var match = matchElement.GetString() == "any" ? SmartMatch.Any : SmartMatch.All;

            if (depth > MostDepth) return Refuse($"{Name(path)}groups nest at most {MostDepth} levels.");

            if (!element.TryGetProperty("rules", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return Refuse($"{Name(path)}`rules` is a list.");
            }

            if (list.GetArrayLength() == 0)
            {
                return Refuse(path.Length == 0 ? "A smart playlist needs at least one rule." : $"Rule {path}: a group needs at least one rule.");
            }

            var children = new List<SmartRule>();
            var index = 0;

            foreach (var item in list.EnumerateArray())
            {
                index++;
                var childPath = path.Length == 0 ? index.ToString(CultureInfo.InvariantCulture) : $"{path}.{index}";

                if (Child(item, childPath, depth) is not { } child) return null;

                children.Add(child);
            }

            return new SmartRule(match, children, null, null, null, null);
        }

        private SmartRule? Child(JsonElement item, string path, int depth)
        {
            if (item.ValueKind != JsonValueKind.Object) return Refuse($"Rule {path}: a rule is an object.");

            if (item.TryGetProperty("rules", out _))
            {
                return Unknown(item, $"rule {path}", "match", "rules") is { } stray
                    ? Refuse(stray)
                    : Group(item, path, depth + 1);
            }

            if (++_conditions > MostConditions) return Refuse($"A smart playlist holds at most {MostConditions} conditions.");

            return Condition(item, path);
        }

        private SmartRule? Condition(JsonElement item, string path)
        {
            if (Unknown(item, $"rule {path}", "field", "operator", "value") is { } stray) return Refuse(stray);

            var name = Text(item, "field");

            if (name is null) return Refuse($"Rule {path}: `field` is missing.");

            if (name == "mood") return Refuse($"Rule {path}: this server holds no moods, so \"mood\" cannot be asked.");

            if (Array.Find(Fields, field => field.Name == name) is not { } field)
            {
                return Refuse($"Rule {path}: unknown field \"{name}\".");
            }

            var operatorName = Text(item, "operator");

            if (operatorName is null) return Refuse($"Rule {path}: `operator` is missing.");

            if (Array.Find(Operators, op => op.Name == operatorName && op.Kind == field.Kind) is not { } found
                || (operatorName == "never" && field.Catalogue != SmartField.Played))
            {
                return Refuse($"Rule {path}: unknown operator \"{operatorName}\" for field \"{name}\".");
            }

            item.TryGetProperty("value", out var value);

            return Valued(path, field, found.Catalogue, value);
        }

        private SmartRule? Valued(string path, Field field, SmartOperator op, JsonElement value)
        {
            var bare = value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;
            var label = $"Rule {path}: \"{field.Name}\"";

            SmartRule Made(string? text, string? to = null, SmartDateUnit? unit = null, SmartOperator? asked = null) =>
                new(null, null, field.Catalogue, asked ?? op, text, to, unit);

            switch (field.Kind)
            {
                case Kind.Text:
                    return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
                        ? Made(value.GetString())
                        : Refuse($"{label} takes some text.");

                case Kind.Number when op == SmartOperator.Between:
                    return value.ValueKind == JsonValueKind.Array
                        && value.GetArrayLength() == 2
                        && Number(value[0], field) is { } low
                        && Number(value[1], field) is { } high
                            ? Made(low, high)
                            : Refuse($"{label} takes two numbers between its ends.");

                case Kind.Number:
                    return Number(value, field) is { } number ? Made(number) : Refuse($"{label} takes a number.");

                case Kind.Flag:
                    return value.ValueKind is JsonValueKind.True or JsonValueKind.False
                        ? Made(null, asked: value.GetBoolean() ? SmartOperator.IsTrue : SmartOperator.IsFalse)
                        : Refuse($"{label} takes true or false.");

                case Kind.Date when op == SmartOperator.IsEmpty:
                    return bare ? Made(null) : Refuse($"{label} takes no value with \"never\".");

                case Kind.Date when op is SmartOperator.Before or SmartOperator.After:
                    return value.ValueKind == JsonValueKind.String && SmartRules.Day(value.GetString()) is not null
                        ? Made(value.GetString()!.Trim())
                        : Refuse($"{label} takes a date as YYYY-MM-DD.");

                default:
                    return Span(value, label) is { } span ? Made(span.Amount, unit: span.Unit) : null;
            }
        }

        private (string Amount, SmartDateUnit Unit)? Span(JsonElement value, string label)
        {
            if (value.ValueKind != JsonValueKind.Object
                || !value.TryGetProperty("amount", out var amount)
                || amount.ValueKind != JsonValueKind.Number
                || !amount.TryGetInt32(out var count)
                || Text(value, "unit") is not { } unitName
                || UnitNamed(unitName) is not { } unit)
            {
                Refuse($"{label} takes an amount and a unit: days, weeks, months or years.");
                return null;
            }

            if (count < 1 || count > SmartRules.MostOf(unit))
            {
                Refuse($"{label} takes from 1 to {SmartRules.MostOf(unit)} {unitName}.");
                return null;
            }

            return (count.ToString(CultureInfo.InvariantCulture), unit);
        }

        private static SmartDateUnit? UnitNamed(string name) => name switch
        {
            "days" => SmartDateUnit.Days,
            "weeks" => SmartDateUnit.Weeks,
            "months" => SmartDateUnit.Months,
            "years" => SmartDateUnit.Years,
            _ => null,
        };

        /// <summary>A number in the catalogue's units, as text; null where it is not a finite number.</summary>
        private static string? Number(JsonElement value, Field field)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) || !double.IsFinite(number)) return null;

            return (number * field.ToCatalogue).ToString("R", CultureInfo.InvariantCulture);
        }

        private (SmartSort Sort, bool Reverse, SmartField? Field) OrderOf(JsonElement root)
        {
            if (!root.TryGetProperty("sort", out var sort) || sort.ValueKind == JsonValueKind.Null)
            {
                return (SmartSort.Added, false, SmartField.Title);
            }

            if (sort.ValueKind != JsonValueKind.Object || Unknown(sort, "`sort`", "by", "descending") is not null)
            {
                Refuse("`sort` is an object with `by` and `descending`.");
                return default;
            }

            var by = Text(sort, "by");
            var descending = sort.TryGetProperty("descending", out var flag) && flag.ValueKind == JsonValueKind.True;

            if (sort.TryGetProperty("descending", out var given)
                && given.ValueKind is not (JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null))
            {
                Refuse("`sort.descending` is true or false.");
                return default;
            }

            if (by == RandomSort) return (SmartSort.Random, false, null);

            if (Array.Find(Sorts, known => known.Name == by) is not { } order)
            {
                Refuse($"`sort.by` is one of random, {string.Join(", ", Sorts.Select(known => known.Name))}.");
                return default;
            }

            return (SmartSort.Added, descending != order.NewestFirst, order.Catalogue);
        }

        private int? Limit(JsonElement root)
        {
            if (!root.TryGetProperty("limit", out var limit) || limit.ValueKind == JsonValueKind.Null) return DefaultLimit;

            if (limit.ValueKind != JsonValueKind.Number || !limit.TryGetInt32(out var count) || count < 1 || count > MostLimit)
            {
                Refuse($"`limit` is a whole number from 1 to {MostLimit}.");
                return null;
            }

            return count;
        }

        private static string? Text(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        private static string? Unknown(JsonElement element, string what, params string[] known)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (!known.Contains(property.Name)) return $"Unknown property `{property.Name}` in {what}.";
            }

            return null;
        }

        private static string Name(string path) => path.Length == 0 ? "The rules' " : $"Rule {path}: ";

        /// <summary>Records the problem if none is yet, and answers null so a caller can return it.</summary>
        private SmartRule? Refuse(string problem)
        {
            Problem ??= problem;
            return null;
        }
    }

    /// <summary>
    /// The rules as a client reads them, JSON; null where a client has no word
    /// for them: a field, a question, a limit or a depth the wire lacks.
    /// </summary>
    public static string? Describe(SmartCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (criteria.Limit is not ({ } limit and >= 1 and <= MostLimit)) return null;

        var conditions = 0;

        if (DescribeGroup(criteria.Rules, depth: 1, ref conditions) is not { } root) return null;

        if (DescribeSort(criteria) is not { } sort) return null;

        root["sort"] = sort;
        root["limit"] = limit;

        return root.ToJsonString(Compact);
    }

    private static JsonObject? DescribeGroup(SmartRule group, int depth, ref int conditions)
    {
        if (group.Rules is not { Count: > 0 } children || depth > MostDepth) return null;

        var list = new JsonArray();

        foreach (var child in children)
        {
            JsonObject? described;

            if (child.Rules is not null)
            {
                described = DescribeGroup(child, depth + 1, ref conditions);
            }
            else if (++conditions > MostConditions)
            {
                return null;
            }
            else
            {
                described = DescribeCondition(child);
            }

            if (described is null) return null;

            list.Add(described);
        }

        return new JsonObject
        {
            ["match"] = group.Match == SmartMatch.Any ? "any" : "all",
            ["rules"] = list,
        };
    }

    private static JsonObject? DescribeCondition(SmartRule rule)
    {
        if (rule.Field is not { } catalogueField
            || rule.Operator is not { } op
            || Array.Find(Fields, field => field.Catalogue == catalogueField) is not { } field)
        {
            return null;
        }

        var asked = op is SmartOperator.IsFalse ? SmartOperator.IsTrue : op;

        if (Array.Find(Operators, known => known.Catalogue == asked && known.Kind == field.Kind) is not { } named
            || (named.Name == "never" && field.Catalogue != SmartField.Played))
        {
            return null;
        }

        JsonNode? value = field.Kind switch
        {
            Kind.Flag => JsonValue.Create(op == SmartOperator.IsTrue),
            Kind.Date when asked == SmartOperator.IsEmpty => null,
            Kind.Date when asked is SmartOperator.Before or SmartOperator.After => JsonValue.Create(rule.Value),
            Kind.Date => new JsonObject
            {
                ["amount"] = int.Parse(rule.Value!, CultureInfo.InvariantCulture),
                ["unit"] = (rule.Unit ?? SmartDateUnit.Days).ToString().ToLowerInvariant(),
            },
            Kind.Number when asked == SmartOperator.Between => new JsonArray(Wire(rule.Value, field), Wire(rule.To, field)),
            Kind.Number => Wire(rule.Value, field),
            _ => JsonValue.Create(rule.Value),
        };

        if (field.Kind != Kind.Date || asked != SmartOperator.IsEmpty)
        {
            if (value is null) return null;
        }

        var condition = new JsonObject { ["field"] = field.Name, ["operator"] = named.Name };

        if (value is not null) condition["value"] = value;

        return condition;
    }

    /// <summary>A number the catalogue holds back in the wire's units, whole where it is whole.</summary>
    private static JsonValue? Wire(string? text, Field field)
    {
        if (SmartRules.Number(text) is not { } number) return null;

        var scaled = Math.Round(number / field.ToCatalogue, 6);

        return scaled == Math.Floor(scaled) && Math.Abs(scaled) < long.MaxValue
            ? JsonValue.Create((long)scaled)
            : JsonValue.Create(scaled);
    }

    private static JsonObject? DescribeSort(SmartCriteria criteria)
    {
        if (criteria is { SortField: null, Sort: SmartSort.Random })
        {
            return new JsonObject { ["by"] = RandomSort, ["descending"] = false };
        }

        var field = criteria.SortField ?? criteria.Sort switch
        {
            SmartSort.Title => SmartField.Title,
            SmartSort.Artist => SmartField.Artist,
            SmartSort.Album => SmartField.Album,
            SmartSort.Year => SmartField.Year,
            SmartSort.Length => SmartField.Length,
            SmartSort.Added => SmartField.Added,
            _ => (SmartField?)null,
        };

        if (Array.Find(Sorts, known => known.Catalogue == field) is not { } order) return null;

        return new JsonObject { ["by"] = order.Name, ["descending"] = criteria.Reverse != order.NewestFirst };
    }
}
