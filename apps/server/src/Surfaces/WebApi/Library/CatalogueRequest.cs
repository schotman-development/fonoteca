using Fonoteca.Library.Browsing;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Http;

namespace Fonoteca.WebApi.Library;

/// <summary>What every catalogue read asks of its request: the caller's folders, and a text and page that are fit to use.</summary>
internal static class CatalogueRequest
{
    public const int MostTextLength = 200;

    /// <summary>What the caller's folders hold; every catalogue query is made within it.</summary>
    public static MusicScope ScopeOf(HttpContext context) => new(SignedInFilter.AccountOf(context).MusicRootIds);

    public static string AccountIdOf(HttpContext context) => SignedInFilter.AccountOf(context).Id;

    /// <summary>A text a person typed is cut at a length no person types, so a request cannot ask for a million words.</summary>
    public static IResult? RefuseText(string? text) =>
        text is { Length: > MostTextLength }
            ? Problems.Refused(StatusCodes.Status400BadRequest, $"A text is at most {MostTextLength} characters")
            : null;

    public static int OffsetOf(int? offset) => Math.Max(offset ?? 0, 0);

    /// <summary>
    /// A name from the query, in any case: a client writes <c>noCover</c> where the type says <c>NoCover</c>.
    /// A number is not a name, so <c>3</c> is refused rather than read as the third value.
    /// </summary>
    public static IResult? Parse<TEnum>(string? raw, out TEnum? value)
        where TEnum : struct, Enum
    {
        value = null;
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        if (!char.IsLetter(raw[0]) || !Enum.TryParse<TEnum>(raw, ignoreCase: true, out var named) || !Enum.IsDefined(named))
        {
            return Problems.Refused(StatusCodes.Status400BadRequest, $"{typeof(TEnum).Name} has no value '{raw}'");
        }

        value = named;
        return null;
    }
}
