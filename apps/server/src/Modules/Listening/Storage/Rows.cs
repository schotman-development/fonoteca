namespace Fonoteca.Listening.Storage;

internal interface IOwnedRow
{
    string AccountId { get; }
}

internal sealed class AccountRow
{
    public required string Id { get; init; }
    public required string Username { get; set; }

    /// <summary>The name with its case folded, which no two accounts share.</summary>
    public required string FoldedName { get; set; }

    public int Roles { get; set; }
    public string? Email { get; set; }
    public string? DisplayName { get; set; }
    public int MaximumBitRateKbps { get; set; }
    public int[]? MusicRootIds { get; set; }

    /// <summary>The password, sealed by <see cref="Accounts.PasswordVault"/>.</summary>
    public required byte[] Password { get; set; }
}

internal sealed class HeartRow : IOwnedRow
{
    public required string AccountId { get; init; }
    public required string ItemId { get; init; }
    public DateTimeOffset At { get; init; }
}

internal sealed class RatingRow : IOwnedRow
{
    public required string AccountId { get; init; }
    public required string ItemId { get; init; }
    public int Value { get; init; }
}

internal sealed class PlayRow : IOwnedRow
{
    public long Id { get; init; }
    public required string AccountId { get; init; }
    public required string SongId { get; init; }
    public string? AlbumId { get; init; }
    public DateTimeOffset At { get; init; }

    /// <summary>Taken in from ListenBrainz, so it is never sent back.</summary>
    public bool IsImported { get; init; }

    /// <summary>
    /// Kept here and not yet sent to ListenBrainz. A flag on the play rather than a place in the ids:
    /// a play committed late, with an id below ones already sent, is still found.
    /// </summary>
    public bool IsWaitingToBeSent { get; init; }
}

/// <summary>An account's ListenBrainz: who it is there and the token it sends with.</summary>
internal sealed class ListenBrainzLinkRow : IOwnedRow
{
    public required string AccountId { get; init; }
    public required string ListenBrainzUser { get; set; }

    /// <summary>The token, sealed by <see cref="Accounts.PasswordVault"/>.</summary>
    public required byte[] Token { get; set; }
}

internal sealed class PlaylistRow
{
    public required string Id { get; init; }
    public required string OwnerId { get; init; }
    public AccountRow? Owner { get; init; }
    public required string Name { get; set; }
    public string Comment { get; set; } = string.Empty;
    public bool IsPublic { get; set; }
    public required string[] SongIds { get; set; }
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset Changed { get; set; }
}

internal sealed class PlayQueueRow : IOwnedRow
{
    public required string AccountId { get; init; }
    public required string[] SongIds { get; init; }
    public int? CurrentIndex { get; init; }
    public long PositionMilliseconds { get; init; }
    public required string ChangedBy { get; init; }
    public DateTimeOffset Changed { get; init; }
}

/// <summary>A sign-in on the web API. The token is never kept, only its hash.</summary>
internal sealed class SessionRow : IOwnedRow
{
    public required string TokenHash { get; init; }
    public required string AccountId { get; init; }
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset LastUsed { get; set; }
    public DateTimeOffset Expires { get; set; }
}

/// <summary>A key an account made for another program. The key is never kept, only its hash.</summary>
internal sealed class ApiKeyRow : IOwnedRow
{
    public required string Id { get; init; }
    public required string AccountId { get; init; }
    public required string Name { get; init; }
    public required string KeyHash { get; init; }
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset? LastUsed { get; set; }
}

internal sealed class AvatarRow : IOwnedRow
{
    public required string AccountId { get; init; }
    public required byte[] Content { get; set; }
    public required string ContentType { get; set; }
}
