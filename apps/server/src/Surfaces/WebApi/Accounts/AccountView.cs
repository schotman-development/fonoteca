using Fonoteca.Listening.Accounts;

namespace Fonoteca.WebApi.Accounts;

/// <summary>An account as the API shows it: no secret, roles by name, and null roots for all of them.</summary>
internal sealed record AccountView(
    string Username,
    string DisplayName,
    IReadOnlyList<string> Roles,
    string RoleText,
    string? Email,
    int MaximumBitRateKbps,
    IReadOnlyList<int>? MusicRootIds)
{
    private static readonly (AccountRoles Role, string Name)[] Names =
    [
        (AccountRoles.Admin, "admin"),
        (AccountRoles.Settings, "settings"),
        (AccountRoles.Stream, "stream"),
        (AccountRoles.Download, "download"),
        (AccountRoles.Upload, "upload"),
        (AccountRoles.CoverArt, "coverArt"),
        (AccountRoles.Comment, "comment"),
    ];

    // The design's order. Stream is shown as Play, and the playlist role is always true so it has no label;
    // Comment has none in the design.
    private static readonly (AccountRoles Role, string Label)[] Labels =
    [
        (AccountRoles.Admin, "Admin"),
        (AccountRoles.Settings, "Settings"),
        (AccountRoles.Upload, "Upload"),
        (AccountRoles.Download, "Download"),
        (AccountRoles.CoverArt, "Covers"),
        (AccountRoles.Stream, "Play"),
    ];

    public static AccountView Of(Account account) =>
        new(
            account.Username,
            string.IsNullOrWhiteSpace(account.DisplayName) ? account.Username : account.DisplayName,
            Names.Where(each => account.Roles.HasFlag(each.Role)).Select(each => each.Name).ToList(),
            string.Join(", ", Labels.Where(each => account.Roles.HasFlag(each.Role)).Select(each => each.Label)),
            account.Email,
            account.MaximumBitRateKbps,
            account.MusicRootIds);

    /// <summary>The roles the names stand for, or null where one is not a role.</summary>
    public static AccountRoles? ParseRoles(IEnumerable<string>? names)
    {
        var roles = AccountRoles.None;
        foreach (var name in names ?? [])
        {
            var found = Names.FirstOrDefault(each => each.Name == name);
            if (found.Name is null)
            {
                return null;
            }

            roles |= found.Role;
        }

        return roles;
    }
}
