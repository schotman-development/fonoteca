using System.Globalization;
using Fonoteca.Library.Browsing;
using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Authentication;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Users;

/// <summary>
/// The spec's User management category. Everybody may read themselves and, with the settings role,
/// change their own password, an admin too; everything else takes an admin. Everything a request asks for is
/// checked before anything is saved.
/// </summary>
public static class UserEndpoints
{
    private const int MaximumUsernameLength = 100;

    private static readonly int[] BitRateLimits = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    // The protocol's role parameters this server keeps, and what a new user has where one is not given.
    private static readonly (string Parameter, AccountRoles Role, bool IsGiven)[] Roles =
    [
        ("adminRole", AccountRoles.Admin, false),
        ("settingsRole", AccountRoles.Settings, true),
        ("streamRole", AccountRoles.Stream, true),
        ("downloadRole", AccountRoles.Download, false),
        ("uploadRole", AccountRoles.Upload, false),
        ("coverArtRole", AccountRoles.CoverArt, false),
        ("commentRole", AccountRoles.Comment, false),
    ];

    public static void MapUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonic("getUser", GetUserAsync);
        endpoints.MapSubsonic("getUsers", GetUsersAsync);
        endpoints.MapSubsonic("createUser", CreateUserAsync);
        endpoints.MapSubsonic("updateUser", UpdateUserAsync);
        endpoints.MapSubsonic("deleteUser", DeleteUserAsync);
        endpoints.MapSubsonic("changePassword", ChangePasswordAsync);
    }

    private static async Task<SubsonicPayload?> GetUserAsync(SubsonicCall call)
    {
        var username = call.Parameters.Require("username");
        var account = call.Account;
        if (username != account.Username)
        {
            call.Demand(AccountRoles.Admin);
            account = await FindAsync(call, username).ConfigureAwait(false);
        }

        var roots = await FindRootIdsAsync(call).ConfigureAwait(false);
        return new("user", ToUser(account, roots));
    }

    private static async Task<SubsonicPayload?> GetUsersAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Admin);
        var accounts = await Accounts(call).GetAllAsync(call.CancellationToken).ConfigureAwait(false);
        var roots = await FindRootIdsAsync(call).ConfigureAwait(false);
        return new("users", new UserList { User = accounts.Select(account => ToUser(account, roots)).ToList() });
    }

    private static async Task<SubsonicPayload?> CreateUserAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Admin);
        var parameters = call.Parameters;
        var username = parameters.RequireText("username");
        if (username.EnumerateRunes().Count() > MaximumUsernameLength)
        {
            throw new SubsonicException(SubsonicErrorCode.Generic, $"A username is at most {MaximumUsernameLength} characters.");
        }

        var password = ReadPassword(parameters);
        var defaults = Roles.Where(role => role.IsGiven)
            .Aggregate(AccountRoles.None, (roles, role) => roles | role.Role);
        var email = parameters.RequireText("email");
        var apply = await ReadChangesAsync(call).ConfigureAwait(false);
        var account = apply(new Account(username) { Roles = defaults, Email = email });

        EnsureDone(await Accounts(call).AddAsync(account, password, call.CancellationToken).ConfigureAwait(false));
        return null;
    }

    private static async Task<SubsonicPayload?> UpdateUserAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Admin);
        var parameters = call.Parameters;
        var saved = await FindAsync(call, parameters.Require("username")).ConfigureAwait(false);
        var password = parameters.Has("password") ? ReadPassword(parameters) : null;
        var apply = await ReadChangesAsync(call).ConfigureAwait(false);

        // Applied to the account as it is when the change's turn comes, so a concurrent update of
        // another field is not undone.
        EnsureDone(await Accounts(call).ChangeAsync(saved.Username, apply, call.CancellationToken).ConfigureAwait(false));
        if (password is not null)
        {
            await SetPasswordAsync(call, saved.Username, password).ConfigureAwait(false);
        }

        return null;
    }

    private static async Task<SubsonicPayload?> DeleteUserAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Admin);
        var username = call.Parameters.Require("username");
        EnsureDone(await Accounts(call).DeleteAsync(username, call.CancellationToken).ConfigureAwait(false));
        return null;
    }

    private static async Task<SubsonicPayload?> ChangePasswordAsync(SubsonicCall call)
    {
        var username = call.Parameters.Require("username");
        call.Demand(username == call.Account.Username ? AccountRoles.Settings : AccountRoles.Admin);

        await SetPasswordAsync(call, username, ReadPassword(call.Parameters)).ConfigureAwait(false);
        return null;
    }

    /// <summary>What the request says about an account, to lay over the account as it is; checked before it is returned.</summary>
    private static async Task<Func<Account, Account>> ReadChangesAsync(SubsonicCall call)
    {
        var parameters = call.Parameters;
        if (parameters.FindFlag("ldapAuthenticated") == true)
        {
            throw new SubsonicException(SubsonicErrorCode.Generic, "LDAP is not supported.");
        }

        var roleFlags = Roles.Select(role => (role.Role, Flag: parameters.FindFlag(role.Parameter))).ToList();
        var email = parameters.FindText("email");
        var bitRateLimit = ReadBitRateLimit(parameters);
        var rootIds = parameters.Has("musicFolderId") ? await ReadRootsAsync(call).ConfigureAwait(false) : null;

        return account =>
        {
            var roles = account.Roles;
            foreach (var (role, flag) in roleFlags)
            {
                roles = flag switch
                {
                    true => roles | role,
                    false => roles & ~role,
                    null => roles,
                };
            }

            return account with
            {
                Roles = roles,
                Email = email ?? account.Email,
                MaximumBitRateKbps = bitRateLimit ?? account.MaximumBitRateKbps,
                MusicRootIds = rootIds ?? account.MusicRootIds,
            };
        };
    }

    private static int? ReadBitRateLimit(SubsonicParameters parameters)
    {
        if (!parameters.Has("maxBitRate"))
        {
            return null;
        }

        var kbps = parameters.RequireNumber("maxBitRate");
        return BitRateLimits.Contains(kbps)
            ? kbps
            : throw new SubsonicException(
                SubsonicErrorCode.Generic,
                $"maxBitRate must be one of {string.Join(", ", BitRateLimits)}.");
    }

    // The roots named and no others: one added later is not theirs, even where all were named.
    private static async Task<IReadOnlyList<int>> ReadRootsAsync(SubsonicCall call)
    {
        var roots = await FindRootIdsAsync(call).ConfigureAwait(false);
        return call.Parameters.FindAll("musicFolderId")
            .Select(text => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                            && roots.Contains(id)
                ? id
                : throw SubsonicException.NotFound("Music folder"))
            .Distinct()
            .Order()
            .ToList();
    }

    private static string ReadPassword(SubsonicParameters parameters)
    {
        var password = SubsonicAuthentication.DecodePassword(parameters.Require("password"));
        return password.Contains('\0')
            ? throw new SubsonicException(SubsonicErrorCode.Generic, "A NUL character is not allowed: password")
            : password.Length > 0 ? password : throw SubsonicException.MissingParameter("password");
    }

    private static User ToUser(Account account, IReadOnlyList<int> roots) => new()
    {
        Username = account.Username,
        Email = account.Email,
        MaxBitRate = account.MaximumBitRateKbps > 0 ? account.MaximumBitRateKbps : null,
        Folder = roots.Where(new MusicScope(account.MusicRootIds).Holds).ToList(),
        AdminRole = account.IsAdmin,
        SettingsRole = account.Roles.HasFlag(AccountRoles.Settings),
        StreamRole = account.Roles.HasFlag(AccountRoles.Stream),
        DownloadRole = account.Roles.HasFlag(AccountRoles.Download),
        UploadRole = account.Roles.HasFlag(AccountRoles.Upload),
        CoverArtRole = account.Roles.HasFlag(AccountRoles.CoverArt),
        CommentRole = account.Roles.HasFlag(AccountRoles.Comment),

        // Everybody scrobbles and keeps playlists; the spec has the playlist role change nothing.
        ScrobblingEnabled = true,
        PlaylistRole = true,

        // What this server does not have.
        PodcastRole = false,
        JukeboxRole = false,
        ShareRole = false,
        VideoConversionRole = false,
    };

    private static async Task<Account> FindAsync(SubsonicCall call, string username) =>
        await Accounts(call).FindAsync(username, call.CancellationToken).ConfigureAwait(false)
        ?? throw SubsonicException.NotFound("User");

    private static async Task SetPasswordAsync(SubsonicCall call, string username, string password) =>
        EnsureDone(await Accounts(call)
            .SetPasswordAsync(username, password, call.CancellationToken)
            .ConfigureAwait(false));

    private static async Task<IReadOnlyList<int>> FindRootIdsAsync(SubsonicCall call)
    {
        var folders = call.Services.GetRequiredService<ILibraryFolders>();
        var roots = await folders.GetRootsAsync(call.CancellationToken).ConfigureAwait(false);
        return roots.Select(root => root.Id).ToList();
    }

    private static void EnsureDone(AccountChange change)
    {
        switch (change)
        {
            case AccountChange.NotFound:
                throw SubsonicException.NotFound("User");
            case AccountChange.NameTaken:
                throw new SubsonicException(SubsonicErrorCode.Generic, "The username is taken.");
            case AccountChange.LastAdmin:
                throw new SubsonicException(SubsonicErrorCode.Generic, "The last admin cannot be removed.");
        }
    }

    private static IAccounts Accounts(SubsonicCall call) => call.Services.GetRequiredService<IAccounts>();
}
