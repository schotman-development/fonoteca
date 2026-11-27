using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Fonoteca.Ingest;

/// <summary>
/// A PDF's pages as JPEGs, so no client needs a PDF renderer: poppler's
/// <c>pdftoppm</c> and <c>pdfinfo</c>, run as subprocesses.
/// </summary>
/// <remarks>
/// Each page is rendered once and kept in <paramref name="directory"/>, named
/// by the file's place, size and modification time, the page and the size, so a
/// replaced PDF is rendered again and a cleared directory only costs rendering.
/// A missing binary or a document poppler cannot read answers null; the caller
/// says so, and every other booklet call still works.
/// </remarks>
public sealed class PdfPageRenderer(string pdftoppmPath, string pdfinfoPath, string directory) : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    // A shelf of thumbnails asks for a page of each at once; one process per core.
    private readonly SemaphoreSlim _slots = new(Environment.ProcessorCount);

    /// <summary>How many pages the document has, or null where poppler could not say.</summary>
    public async Task<int?> CountPagesAsync(string pdf, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await ProcessRunner.RunAsync(pdfinfoPath, [pdf], Timeout, cancellationToken).ConfigureAwait(false);

            if (!result.Succeeded) return null;

            var line = result.StandardOutput.Split('\n').FirstOrDefault(row => row.StartsWith("Pages:", StringComparison.Ordinal));

            return line is not null && int.TryParse(line["Pages:".Length..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var pages) ? pages : null;
        }
        catch (ProcessStartFailedException)
        {
            return null;
        }
    }

    /// <summary>One page (1-based) with its longest side at most <paramref name="size"/> pixels, or null where it could not be made.</summary>
    public async Task<byte[]?> RenderAsync(string pdf, int page, int size, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);

        var info = new FileInfo(pdf);
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{page}|{size}"))));
        var kept = Path.Combine(directory, key + ".jpg");

        if (File.Exists(kept)) return await File.ReadAllBytesAsync(kept, cancellationToken).ConfigureAwait(false);

        await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);

        var made = Path.Combine(directory, $"{key}.{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(directory);

            var result = await ProcessRunner
                .RunAsync(
                    pdftoppmPath,
                    ["-jpeg", "-jpegopt", "quality=85", "-f", page.ToString(CultureInfo.InvariantCulture), "-l", page.ToString(CultureInfo.InvariantCulture), "-scale-to", size.ToString(CultureInfo.InvariantCulture), "-singlefile", pdf, made],
                    Timeout,
                    cancellationToken)
                .ConfigureAwait(false);

            if (!result.Succeeded || !File.Exists(made + ".jpg")) return null;

            File.Move(made + ".jpg", kept, overwrite: true);

            return await File.ReadAllBytesAsync(kept, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is ProcessStartFailedException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();
}
