namespace Fonoteca.Listening.Accounts;

public interface IAvatars
{
    /// <summary>The user's picture, null where there is no such user or no picture.</summary>
    Task<Avatar?> FindAsync(string username, CancellationToken cancellationToken);
}

/// <summary><see cref="ContentType"/> is that of a raster image.</summary>
public sealed record Avatar(byte[] Content, string ContentType);
