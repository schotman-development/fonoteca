namespace Fonoteca.Activity;

/// <summary>Where a reader's day begins, which is not where UTC's does.</summary>
internal static class Days
{
    public static DateTimeOffset StartUtc(DateTimeOffset at, int utcOffsetMinutes)
    {
        var offset = TimeSpan.FromMinutes(utcOffsetMinutes);
        var local = at.ToOffset(offset);
        return new DateTimeOffset(local.Date, offset).ToUniversalTime();
    }

    public static DateOnly DateOf(DateTimeOffset at, int utcOffsetMinutes) =>
        DateOnly.FromDateTime(at.ToOffset(TimeSpan.FromMinutes(utcOffsetMinutes)).Date);
}
