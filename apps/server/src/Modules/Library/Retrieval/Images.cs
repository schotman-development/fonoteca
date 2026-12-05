using System.ComponentModel;
using System.Diagnostics;

namespace Fonoteca.Library.Retrieval;

/// <summary>
/// Pictures out of a library anybody may have put them in: served only where the bytes are those of
/// a raster image, whatever a name or tag says they are.
/// </summary>
internal static class Images
{
    public const int LargestBytes = 20 * 1024 * 1024;

    public static string? ContentTypeOf(ReadOnlySpan<byte> content) =>
        content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) ? "image/png"
        : content.StartsWith("GIF8"u8) ? "image/gif"
        : content.Length > 12 && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8) ? "image/webp"
        : null;

    /// <summary>
    /// No side longer than <paramref name="size"/>, as a JPEG where the picture was one and a PNG
    /// otherwise; null where ffmpeg cannot read it.
    /// </summary>
    public static async Task<(byte[] Content, string ContentType)?> ScaleAsync(
        string ffmpegPath,
        byte[] content,
        string contentType,
        int size,
        CancellationToken cancellationToken)
    {
        var isJpeg = contentType == "image/jpeg";
        var start = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        string[] arguments =
        [
            "-v", "error", "-protocol_whitelist", "pipe", "-i", "pipe:0", "-frames:v", "1",
            "-vf", $"scale=w='min({size},iw)':h='min({size},ih)':force_original_aspect_ratio=decrease",
            "-f", "image2pipe", "-c:v", isJpeg ? "mjpeg" : "png", "pipe:1",
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            try
            {
                using var scaled = new MemoryStream();
                var output = process.StandardOutput.BaseStream.CopyToAsync(scaled, cancellationToken);
                var errors = process.StandardError.ReadToEndAsync(cancellationToken);
                try
                {
                    await process.StandardInput.BaseStream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                    process.StandardInput.Close();
                }
                catch (IOException)
                {
                    // ffmpeg gave up on the input; its exit code says so.
                }

                await Task.WhenAll(output, errors, process.WaitForExitAsync(cancellationToken)).ConfigureAwait(false);
                return process.ExitCode == 0 && scaled.Length > 0
                    ? (scaled.ToArray(), isJpeg ? "image/jpeg" : "image/png")
                    : null;
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw;
            }
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
