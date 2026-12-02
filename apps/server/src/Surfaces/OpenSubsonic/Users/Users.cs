namespace Fonoteca.OpenSubsonic.Users;

public sealed record User
{
    public required string Username { get; init; }
    public string? Email { get; init; }
    public required bool ScrobblingEnabled { get; init; }
    public int? MaxBitRate { get; init; }
    public required bool AdminRole { get; init; }
    public required bool SettingsRole { get; init; }
    public required bool DownloadRole { get; init; }
    public required bool UploadRole { get; init; }
    public required bool PlaylistRole { get; init; }
    public required bool CoverArtRole { get; init; }
    public required bool CommentRole { get; init; }
    public required bool PodcastRole { get; init; }
    public required bool StreamRole { get; init; }
    public required bool JukeboxRole { get; init; }
    public required bool ShareRole { get; init; }
    public required bool VideoConversionRole { get; init; }
    public DateTimeOffset? AvatarLastChanged { get; init; }
    public IReadOnlyList<int>? Folder { get; init; }
}

/// <summary>The spec's <c>Users</c>.</summary>
public sealed record UserList
{
    public IReadOnlyList<User>? User { get; init; }
}
