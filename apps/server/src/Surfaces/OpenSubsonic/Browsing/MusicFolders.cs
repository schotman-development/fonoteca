namespace Fonoteca.OpenSubsonic.Browsing;

public sealed record MusicFolder
{
    public required int Id { get; init; }
    public string? Name { get; init; }
}

public sealed record MusicFolders
{
    public IReadOnlyList<MusicFolder>? MusicFolder { get; init; }
}
