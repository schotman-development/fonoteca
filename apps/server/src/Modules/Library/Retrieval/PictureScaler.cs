namespace Fonoteca.Library.Retrieval;

internal sealed class PictureScaler(LibraryOptions options) : IPictureScaler, IDisposable
{
    // A GIF would be a moving picture, and ffmpeg takes its first frame only.
    private static readonly HashSet<string> Accepted = ["image/png", "image/jpeg", "image/webp"];

    // A small file can decode to a huge picture, so few are decoded at once and none for long.
    private static readonly TimeSpan LongestScale = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _scaling = new(2);

    public async Task<(byte[] Content, string ContentType)?> ScaleAsync(
        byte[] content,
        int size,
        CancellationToken cancellationToken)
    {
        var contentType = Images.ContentTypeOf(content);
        if (contentType is null || !Accepted.Contains(contentType))
        {
            return null;
        }

        await _scaling.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(LongestScale);
            return await Images.ScaleAsync(options.FfmpegPath, content, contentType, size, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Too slow to be a picture anybody meant to send.
            return null;
        }
        finally
        {
            _scaling.Release();
        }
    }

    public void Dispose() => _scaling.Dispose();
}
