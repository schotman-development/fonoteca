using System.Globalization;

namespace Fonoteca.Library.Playlists;

/// <summary>Whether rules are ones the library can run, and why not where they are not. Rules come from a client or a file somebody edited.</summary>
public static class SmartRulesCheck
{
    public const int MostConditions = 50;
    public const int MostDepth = 4;
    public const int MostValues = 100;
    public const int MostTextLength = 200;
    public const int MostLimit = 10_000;

    /// <summary>Null where the rules are fine.</summary>
    public static string? Problem(SmartRules? rules)
    {
        if (rules is null)
        {
            return "Rules are needed";
        }

        if (!SmartOrders.All.Contains(rules.Order))
        {
            return $"The order is one of {string.Join(", ", SmartOrders.All)}";
        }

        if (rules.Limit is < 1 or > MostLimit)
        {
            return $"A limit is from 1 to {MostLimit}, or none";
        }

        var conditions = 0;
        return Problem(rules.Where, 1, ref conditions);
    }

    private static string? Problem(SmartGroup? group, int depth, ref int conditions)
    {
        if (group?.Conditions is null || group.Groups is null || !Enum.IsDefined(group.Match))
        {
            return "A group needs a match and its conditions and groups";
        }

        if (depth > MostDepth)
        {
            return $"Groups go at most {MostDepth} deep";
        }

        foreach (var condition in group.Conditions)
        {
            conditions++;
            if (conditions > MostConditions)
            {
                return $"At most {MostConditions} conditions";
            }

            if (Problem(condition) is { } problem)
            {
                return problem;
            }
        }

        foreach (var inner in group.Groups)
        {
            if (Problem(inner, depth + 1, ref conditions) is { } problem)
            {
                return problem;
            }
        }

        return null;
    }

    private static string? Problem(SmartCondition? condition)
    {
        if (condition?.Values is null || SmartFields.All.FirstOrDefault(field => field.Id == condition.Field) is not { } field)
        {
            return $"A condition names one of the fields {string.Join(", ", SmartFields.All.Select(each => each.Id))}";
        }

        if (!field.Operators.Contains(condition.Operator))
        {
            return $"{field.Label} takes {string.Join(", ", field.Operators)}";
        }

        var wantsSeveral = condition.Operator is SmartOperators.IsAnyOf or SmartOperators.IsNoneOf;
        if (wantsSeveral ? condition.Values.Count is < 1 or > MostValues : condition.Values.Count != 1)
        {
            return wantsSeveral ? $"{field.Label} needs from 1 to {MostValues} values" : $"{field.Label} needs one value";
        }

        return condition.Values.Any(value => value is null || value.Length > MostTextLength || value.Contains('\0'))
            ? $"A value is text of at most {MostTextLength} characters"
            : field.Kind is SmartValueKind.Number or SmartValueKind.Days && !condition.Values.All(IsWholeNumber)
                ? $"{field.Label} needs a whole number"
                : null;
    }

    private static bool IsWholeNumber(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);
}
