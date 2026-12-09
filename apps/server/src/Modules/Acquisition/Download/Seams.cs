namespace Fonoteca.Acquisition.Download;

/// <summary>What the host tells Acquisition of the library's folders; modules do not reference each other.</summary>
public interface IMusicRoots
{
    IReadOnlyList<RootFolder> Roots { get; }
}

public sealed record RootFolder(int Id, string Path);

/// <summary>Albums the library already holds, by what it knows of them, not by where files were put.</summary>
public interface IHeldAlbums
{
    /// <summary>A line for a person about each album that is this one, empty where there is none.</summary>
    Task<IReadOnlyList<string>> FindAsync(string artist, string title, CancellationToken cancellationToken);
}

/// <summary>Told once an album has been put in a music root, so the library can catch up.</summary>
public interface IMusicFiled
{
    Task FiledAsync(CancellationToken cancellationToken);
}
