using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace Fonoteca.OpenSubsonic.Protocol;

/// <summary>
/// A request's arguments, from the query string and from a form POST alike. Parsed here because
/// ASP.NET's own readers ignore the case of a name, and its form reader has limits of its own.
/// </summary>
public sealed class SubsonicParameters
{
    private const int MaximumFormBytes = 10 * 1024 * 1024;
    private const string FormContentType = "application/x-www-form-urlencoded";

    private readonly ILookup<string, string> _values;

    private SubsonicParameters(IEnumerable<(string Name, string Value)> arguments) =>
        _values = arguments.ToLookup(argument => argument.Name, argument => argument.Value, StringComparer.Ordinal);

    public static SubsonicParameters FromQuery(HttpRequest request) => new(Parse(request.QueryString.Value));

    public static async Task<SubsonicParameters> ReadAsync(HttpRequest request)
    {
        if (!HasFormBody(request))
        {
            return FromQuery(request);
        }

        var body = await ReadBodyAsync(request, MaximumFormBytes).ConfigureAwait(false);
        return new SubsonicParameters(Parse(request.QueryString.Value).Concat(Parse(body)));
    }

    public bool Has(string name) => _values.Contains(name);

    public string? Find(string name) => _values[name].FirstOrDefault();

    /// <summary>Every value of a name that may be repeated, in the order given.</summary>
    public IReadOnlyList<string> FindAll(string name) => _values[name].ToList();

    /// <summary>
    /// As <see cref="Find"/>, for text that is kept: a store takes no NUL, and nobody types one into a
    /// name, so it is refused rather than left to fail inside the store.
    /// </summary>
    public string? FindText(string name) =>
        Find(name) is { } text && text.Contains('\0')
            ? throw new SubsonicException(SubsonicErrorCode.Generic, $"A NUL character is not allowed: {name}")
            : Find(name);

    /// <summary>As <see cref="Require"/>, for text that is kept; see <see cref="FindText"/>.</summary>
    public string RequireText(string name) => FindText(name) is { Length: > 0 } text ? text : Require(name);

    public string Require(string name) =>
        Find(name) is { Length: > 0 } value ? value : throw SubsonicException.MissingParameter(name);

    /// <summary>The number given, or null where there is none or it is no number.</summary>
    public int? FindNumber(string name) => FindLongNumber(name) is >= int.MinValue and <= int.MaxValue and var number
        ? (int)number
        : null;

    /// <summary>As <see cref="FindNumber"/>, for counts that outgrow 32 bits.</summary>
    public long? FindLongNumber(string name) =>
        // .NET's parsers pass over trailing NULs, which would make a number of "1\0".
        Find(name) is { } text && !text.Contains('\0')
        && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    /// <summary>As <see cref="FindNumber"/>, for numbers with a fraction.</summary>
    public double? FindDecimalNumber(string name) =>
        Find(name) is { } text && !text.Contains('\0')
        && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    public int RequireNumber(string name)
    {
        Require(name);
        return FindNumber(name)
            ?? throw new SubsonicException(SubsonicErrorCode.Generic, $"Parameter is not a number: {name}");
    }

    /// <summary>The yes or no given, in any case, or null where there is none.</summary>
    public bool? FindFlag(string name)
    {
        if (Find(name) is not { } text)
        {
            return null;
        }

        var isTrue = text.Equals("true", StringComparison.OrdinalIgnoreCase);
        return isTrue || text.Equals("false", StringComparison.OrdinalIgnoreCase)
            ? isTrue
            : throw new SubsonicException(SubsonicErrorCode.Generic, $"Parameter is not true or false: {name}");
    }

    /// <summary>How many are asked for, from none up to <paramref name="maximum"/>.</summary>
    public int FindCount(string name, int fallback, int maximum = int.MaxValue) =>
        Math.Clamp(FindNumber(name) ?? fallback, 0, maximum);

    public int FindOffset(string name) => Math.Max(0, FindNumber(name) ?? 0);

    private static bool HasFormBody(HttpRequest request) =>
        HttpMethods.IsPost(request.Method)
        && string.Equals(request.ContentType?.Split(';')[0].Trim(), FormContentType, StringComparison.OrdinalIgnoreCase);

    /// <summary>The body as text, refused where it is longer than <paramref name="maximumBytes"/>.</summary>
    // Only the size of a form is limited, not the count: a long playlist is one `songId` per song.
    internal static async Task<string> ReadBodyAsync(HttpRequest request, int maximumBytes)
    {
        if (request.ContentLength > maximumBytes)
        {
            throw TooLarge();
        }

        using var body = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await request.Body.ReadAsync(buffer, request.HttpContext.RequestAborted).ConfigureAwait(false)) > 0)
        {
            // A chunked body states no length, so it is counted as it arrives.
            if (body.Length + read > maximumBytes)
            {
                throw TooLarge();
            }

            body.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(body.GetBuffer(), 0, (int)body.Length);
    }

    private static IEnumerable<(string Name, string Value)> Parse(string? encoded)
    {
        foreach (var pair in new QueryStringEnumerable(encoded))
        {
            yield return (pair.DecodeName().ToString(), pair.DecodeValue().ToString());
        }
    }

    private static SubsonicException TooLarge() =>
        new(SubsonicErrorCode.Generic, "The request body is too large.");
}
