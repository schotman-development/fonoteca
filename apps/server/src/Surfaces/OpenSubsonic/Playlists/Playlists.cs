using System.Diagnostics.CodeAnalysis;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Playlists;

public record Playlist
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Comment { get; init; }
    public string? Owner { get; init; }
    public bool? Public { get; init; }
    public required int SongCount { get; init; }
    public required int Duration { get; init; }
    public required DateTimeOffset Created { get; init; }
    public required DateTimeOffset Changed { get; init; }
    public string? CoverArt { get; init; }
    public IReadOnlyList<string>? AllowedUser { get; init; }
    public bool? Readonly { get; init; }
    public DateTimeOffset? ValidUntil { get; init; }
}

public sealed record PlaylistWithSongs : Playlist
{
    public PlaylistWithSongs()
    {
    }

    [SetsRequiredMembers]
    public PlaylistWithSongs(Playlist playlist)
        : base(playlist)
    {
    }

    public IReadOnlyList<Child>? Entry { get; init; }
}

/// <summary>The spec's <c>Playlists</c>.</summary>
public sealed record PlaylistList
{
    public IReadOnlyList<Playlist>? Playlist { get; init; }
}
