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
