namespace Fonoteca.Listening.Accounts;

public interface IAvatars
{
    /// <summary>The user's picture, null where there is no such user or no picture.</summary>
    Task<Avatar?> FindAsync(string username, CancellationToken cancellationToken);

    /// <summary>Replaces the account's picture. The content is that of a raster image, which the caller has checked.</summary>
    Task SetAsync(Account account, Avatar avatar, CancellationToken cancellationToken);

    Task RemoveAsync(Account account, CancellationToken cancellationToken);
}

/// <summary><see cref="ContentType"/> is that of a raster image.</summary>
public sealed record Avatar(byte[] Content, string ContentType);
