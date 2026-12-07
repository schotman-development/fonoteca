using Fonoteca.Library.Retrieval;
using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.ListenBrainz;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Accounts;

/// <summary>What the signed-in account does with itself.</summary>
internal static class AccountEndpoints
{
    private const int AvatarPixels = 256;
    private const int LargestAvatarBytes = 1024 * 1024;
    private const int LongestKeyName = 100;

    public static void MapAccountEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/account", (HttpContext context) => Results.Ok(AccountView.Of(SignedInFilter.AccountOf(context))));
        api.MapPut("/account/password", ChangePasswordAsync);

        api.MapGet("/account/api-keys", ListKeysAsync);
        api.MapPost("/account/api-keys", CreateKeyAsync);
        api.MapDelete("/account/api-keys/{id}", RevokeKeyAsync);

        api.MapPut("/account/avatar", SetAvatarAsync);
        api.MapDelete("/account/avatar", RemoveAvatarAsync);
        api.MapGet("/accounts/{username}/avatar", GetAvatarAsync);

        api.MapGet("/account/listenbrainz", GetListenBrainzAsync);
        api.MapPut("/account/listenbrainz", LinkListenBrainzAsync);
        api.MapDelete("/account/listenbrainz", UnlinkListenBrainzAsync);
        api.MapPost("/account/listenbrainz/import", ImportListenBrainzAsync);
    }

    internal sealed record PasswordChange(string? Current, string? New);

    internal sealed record NewKey(string? Name);

    internal sealed record NewLink(string? Token);

    private static async Task<IResult> ChangePasswordAsync(
        PasswordChange request,
        HttpContext context,
        IAccountAuthentication authentication,
        IAccounts accounts,
        ISessions sessions,
        SignInLimiter limiter)
    {
        var account = SignedInFilter.AccountOf(context);
        if (!Problems.Has(account, AccountRoles.Settings))
        {
            return Problems.Forbidden();
        }

        if (Problems.ValidPassword(request.New) is { } invalid)
        {
            return invalid;
        }

        // Knowing the session is not knowing the password, which somebody at an unlocked screen lacks.
        var key = $"{context.Connection.RemoteIpAddress}\n{account.Username.ToUpperInvariant()}";
        var proven = await limiter
            .CheckAsync(
                key,
                () => authentication.VerifyPasswordAsync(account.Username, request.Current ?? string.Empty, context.RequestAborted),
                context.RequestAborted)
            .ConfigureAwait(false);
        if (proven is null)
        {
            return Problems.Refused(StatusCodes.Status403Forbidden, "The current password is wrong");
        }

        var change = await accounts.SetPasswordAsync(account.Username, request.New!, context.RequestAborted).ConfigureAwait(false);
        if (change == AccountChange.Done)
        {
            // Every session ended with the old password, this one too: it is replaced, so the person stays in.
            // The filter has set the old token's cookie already, and a response carries the one.
            context.Response.Headers.Remove("Set-Cookie");
            SessionCookie.Write(context.Response, await sessions.StartAsync(account, context.RequestAborted).ConfigureAwait(false));
        }

        return Problems.Change(change);
    }

    private static async Task<IResult> ListKeysAsync(HttpContext context, IApiKeys keys) =>
        Results.Ok(await keys.ListAsync(SignedInFilter.AccountOf(context), context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> CreateKeyAsync(NewKey request, HttpContext context, IApiKeys keys)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > LongestKeyName || name.Contains('\0'))
        {
            return Problems.Refused(StatusCodes.Status400BadRequest, $"A key needs a name of at most {LongestKeyName} characters");
        }

        var made = await keys.CreateAsync(SignedInFilter.AccountOf(context), name, context.RequestAborted).ConfigureAwait(false);
        return made is { } created
            ? Results.Created($"/api/account/api-keys/{created.Info.Id}", new { created.Info.Id, created.Info.Name, created.Info.Created, created.Key })
            : Problems.Refused(StatusCodes.Status409Conflict, $"An account holds at most {IApiKeys.MostPerAccount} keys");
    }

    private static async Task<IResult> RevokeKeyAsync(string id, HttpContext context, IApiKeys keys) =>
        await keys.RevokeAsync(SignedInFilter.AccountOf(context), id, context.RequestAborted).ConfigureAwait(false)
            ? Results.NoContent()
            : Problems.Refused(StatusCodes.Status404NotFound, "No such key");

    private static async Task<IResult> SetAvatarAsync(HttpContext context, IAvatars avatars, IPictureScaler pictures)
    {
        var content = await ReadLimitedAsync(context.Request.Body, LargestAvatarBytes, context.RequestAborted).ConfigureAwait(false);
        if (content is null)
        {
            return Problems.Refused(StatusCodes.Status413PayloadTooLarge, "A picture is at most 1 MB");
        }

        // By what the bytes are, never by what the sender says they are.
        if (await pictures.ScaleAsync(content, AvatarPixels, context.RequestAborted).ConfigureAwait(false) is not { } scaled)
        {
            return Problems.Refused(StatusCodes.Status415UnsupportedMediaType, "A picture is a PNG, JPEG or WebP image");
        }

        await avatars.SetAsync(SignedInFilter.AccountOf(context), new Avatar(scaled.Content, scaled.ContentType), context.RequestAborted)
            .ConfigureAwait(false);
        return Results.NoContent();
    }

    private static async Task<IResult> RemoveAvatarAsync(HttpContext context, IAvatars avatars)
    {
        await avatars.RemoveAsync(SignedInFilter.AccountOf(context), context.RequestAborted).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static async Task<IResult> GetAvatarAsync(string username, HttpContext context, IAvatars avatars) =>
        await avatars.FindAsync(username, context.RequestAborted).ConfigureAwait(false) is { } avatar
            ? Results.Bytes(avatar.Content, avatar.ContentType)
            : Problems.Refused(StatusCodes.Status404NotFound, "No picture");

    private static async Task<IResult> GetListenBrainzAsync(HttpContext context, IListenBrainzLinks links) =>
        await links.FindAsync(SignedInFilter.AccountOf(context), context.RequestAborted).ConfigureAwait(false) is { } link
            ? Results.Ok(link)
            : Problems.Refused(StatusCodes.Status404NotFound, "Not linked");

    private static async Task<IResult> LinkListenBrainzAsync(NewLink request, HttpContext context, IListenBrainzLinks links)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return Problems.Refused(StatusCodes.Status400BadRequest, "A ListenBrainz token is needed");
        }

        return await links.LinkAsync(SignedInFilter.AccountOf(context), request.Token.Trim(), context.RequestAborted).ConfigureAwait(false)
            is { } link
            ? Results.Ok(link)
            : Problems.Refused(StatusCodes.Status422UnprocessableEntity, "ListenBrainz does not know the token");
    }

    private static async Task<IResult> UnlinkListenBrainzAsync(HttpContext context, IListenBrainzLinks links)
    {
        await links.UnlinkAsync(SignedInFilter.AccountOf(context), context.RequestAborted).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static async Task<IResult> ImportListenBrainzAsync(HttpContext context, IListenBrainzImport import) =>
        await import.ImportAsync(SignedInFilter.AccountOf(context), context.RequestAborted).ConfigureAwait(false) is { } result
            ? Results.Ok(result)
            : Problems.Refused(StatusCodes.Status404NotFound, "Not linked");

    /// <summary>The whole body, or null where it is longer than the most.</summary>
    private static async Task<byte[]?> ReadLimitedAsync(Stream body, int most, CancellationToken cancellationToken)
    {
        using var kept = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (kept.Length + read > most)
            {
                return null;
            }

            kept.Write(buffer, 0, read);
        }

        return kept.ToArray();
    }
}
