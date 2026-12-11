namespace Fonoteca.Listening.Accounts;

/// <summary>A user, without any secret.</summary>
public sealed record Account(string Username)
{
    /// <summary>
    /// Given when the account is added, kept for its life and never given again, so that a later
    /// account of the same name is another one.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    public AccountRoles Roles { get; init; }
    public string? Email { get; init; }

    /// <summary>What the web shows for the account; null until set, then <see cref="Username"/> is shown.</summary>
    public string? DisplayName { get; init; }

    /// <summary>The most a stream may be sent at, 0 for no limit.</summary>
    public int MaximumBitRateKbps { get; init; }

    /// <summary>The music roots the account may see, null for all of them.</summary>
    public IReadOnlyList<int>? MusicRootIds { get; init; }

    public bool IsAdmin => Roles.HasFlag(AccountRoles.Admin);
}

/// <summary>What an account may do. The protocol's roles for what this server does not have are left out.</summary>
[Flags]
public enum AccountRoles
{
    None = 0,
    Admin = 1,
    Settings = 2,
    Stream = 4,
    Download = 8,
    Upload = 16,
    CoverArt = 32,
    Comment = 64,
}
