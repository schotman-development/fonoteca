namespace Fonoteca.Library.Retrieval;

/// <summary>Makes pictures people send into pictures the server may keep and show.</summary>
public interface IPictureScaler
{
    /// <summary>
    /// The picture with no side longer than <paramref name="size"/>, as a JPEG where it was one and a
    /// PNG otherwise. Null where the bytes are not a PNG, JPEG or WebP image ffmpeg can read, whatever
    /// the sender called them.
    /// </summary>
    Task<(byte[] Content, string ContentType)?> ScaleAsync(byte[] content, int size, CancellationToken cancellationToken);
}
