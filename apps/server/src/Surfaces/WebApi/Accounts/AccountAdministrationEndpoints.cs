using Fonoteca.Library.Browsing;
using Fonoteca.Listening.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Accounts;

/// <summary>Every account, for an administrator. The one place an account is given all the music folders again.</summary>
internal static class AccountAdministrationEndpoints
{
    private const int MaximumDisplayNameLength = 100;

    public static void MapAccountAdministrationEndpoints(this IEndpointRouteBuilder api)
    {
        // Admin only, and the web router holds the Settings accounts page to the same rule: the settings role
        // alone opens the page and is answered 403.
        api.MapGet("/accounts", ListAsync);
        api.MapPost("/accounts", AddAsync);
        api.MapPut("/accounts/{username}", SaveAsync);
        api.MapPut("/accounts/{username}/password", SetPasswordAsync);
        api.MapDelete("/accounts/{username}", DeleteAsync);
    }

    /// <summary>
    /// Everything that can be set. A blank <see cref="DisplayName"/> goes back to showing the username. <see cref="MusicRootIds"/> null means all the folders, including any
    /// added later; a list means those and no others.
    /// </summary>
    internal sealed record AccountSettings(
        IReadOnlyList<string>? Roles,
        string? Email,
        int MaximumBitRateKbps,
        IReadOnlyList<int>? MusicRootIds,
        string? DisplayName = null);

    internal sealed record NewAccount(string? Username, string? Password, AccountSettings? Settings);

    internal sealed record NewPassword(string? Password);

    private static async Task<IResult> ListAsync(HttpContext context, IAccounts accounts) =>
        Demand(context) ?? Results.Ok(
            (await accounts.GetAllAsync(context.RequestAborted).ConfigureAwait(false)).Select(AccountView.Of));

    private static async Task<IResult> AddAsync(NewAccount request, HttpContext context, IAccounts accounts, ILibraryFolders folders)
    {
        if (Demand(context) is { } refused)
        {
            return refused;
        }

        if ((Problems.ValidUsername(request.Username) ?? Problems.ValidPassword(request.Password)) is { } invalid)
        {
            return invalid;
        }

        var account = await ReadSettingsAsync(new Account(request.Username!), request.Settings, folders, context.RequestAborted).ConfigureAwait(false);
        return account.Result ?? Problems.Change(await accounts.AddAsync(account.Account!, request.Password!, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> SaveAsync(
        string username,
        AccountSettings request,
        HttpContext context,
        IAccounts accounts,
        ILibraryFolders folders)
    {
        if (Demand(context) is { } refused)
        {
            return refused;
        }

        if (await accounts.FindAsync(username, context.RequestAborted).ConfigureAwait(false) is not { } saved)
        {
            return Problems.Refused(StatusCodes.Status404NotFound, "No such account");
        }

        var account = await ReadSettingsAsync(saved, request, folders, context.RequestAborted).ConfigureAwait(false);
        return account.Result ?? Problems.Change(await accounts.SaveAsync(account.Account!, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> SetPasswordAsync(
        string username,
        NewPassword request,
        HttpContext context,
        IAccounts accounts,
        ISessions sessions)
    {
        if ((Demand(context) ?? Problems.ValidPassword(request.Password)) is { } refused)
        {
            return refused;
        }

        var change = await accounts.SetPasswordAsync(username, request.Password!, context.RequestAborted).ConfigureAwait(false);
        var caller = SignedInFilter.AccountOf(context);
        if (change == AccountChange.Done && caller.Username == username)
        {
            // The new password ended this account's sessions, the caller's too: replaced, as in changing one's own.
            context.Response.Headers.Remove("Set-Cookie");
            SessionCookie.Write(context.Response, await sessions.StartAsync(caller, context.RequestAborted).ConfigureAwait(false));
        }

        return Problems.Change(change);
    }

    private static async Task<IResult> DeleteAsync(string username, HttpContext context, IAccounts accounts) =>
        Demand(context) ?? Problems.Change(await accounts.DeleteAsync(username, context.RequestAborted).ConfigureAwait(false));

    private static IResult? Demand(HttpContext context) =>
        Problems.Has(SignedInFilter.AccountOf(context), AccountRoles.Admin) ? null : Problems.Forbidden();

    private static async Task<(Account? Account, IResult? Result)> ReadSettingsAsync(
        Account account,
        AccountSettings? settings,
        ILibraryFolders folders,
        CancellationToken cancellationToken)
    {
        if (settings is null)
        {
            return (account, null);
        }

        if (AccountView.ParseRoles(settings.Roles) is not { } roles)
        {
            return (null, Problems.Refused(StatusCodes.Status400BadRequest, "Unknown role"));
        }

        if (settings.DisplayName is { Length: > MaximumDisplayNameLength })
        {
            return (null, Problems.Refused(StatusCodes.Status400BadRequest, "A display name is at most 100 characters"));
        }

        if (settings.MaximumBitRateKbps < 0)
        {
            return (null, Problems.Refused(StatusCodes.Status400BadRequest, "A bit rate limit is 0 or more"));
        }

        if (settings.MusicRootIds is not null)
        {
            var known = (await folders.GetRootsAsync(cancellationToken).ConfigureAwait(false)).Select(root => root.Id).ToHashSet();
            if (settings.MusicRootIds.Any(id => !known.Contains(id)))
            {
                return (null, Problems.Refused(StatusCodes.Status404NotFound, "No such music folder"));
            }
        }

        return (
            account with
            {
                Roles = roles,
                Email = settings.Email,
                DisplayName = string.IsNullOrWhiteSpace(settings.DisplayName) ? null : settings.DisplayName.Trim(),
                MaximumBitRateKbps = settings.MaximumBitRateKbps,
                MusicRootIds = settings.MusicRootIds?.Distinct().Order().ToList(),
            },
            null);
    }
}
