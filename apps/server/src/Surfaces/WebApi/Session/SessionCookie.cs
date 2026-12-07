using Fonoteca.Listening.Accounts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.WebApi.Session;

/// <summary>The cookie that holds a session's token: unreadable by script, sent to this site only.</summary>
internal static class SessionCookie
{
    public const string Name = "fonoteca_session";

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    public static string? Read(HttpRequest request) => request.Cookies.TryGetValue(Name, out var token) ? token : null;

    public static void Write(HttpResponse response, string token) =>
        response.Cookies.Append(Name, token, Options(response.HttpContext, Lifetime));

    public static void Clear(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(response.HttpContext, null));

    private static CookieOptions Options(HttpContext context, TimeSpan? lifetime) =>
        new()
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = context.Request.IsHttps,
            Path = "/api",
            MaxAge = lifetime,
        };

    /// <summary>The account the request's session names, or null.</summary>
    public static async Task<Account?> FindAccountAsync(HttpContext context)
    {
        var token = Read(context.Request);
        return token is null
            ? null
            : await context.RequestServices.GetRequiredService<ISessions>()
                .FindAsync(token, context.RequestAborted)
                .ConfigureAwait(false);
    }
}
