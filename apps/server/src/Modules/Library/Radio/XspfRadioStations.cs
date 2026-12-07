using System.Diagnostics.CodeAnalysis;
using System.Xml;
using System.Xml.Linq;

namespace Fonoteca.Library.Radio;

/// <summary>
/// One XSPF file per station in a folder, so the stations go wherever the music goes. A station's
/// id is <c>ir-</c> and its file's name without the extension, kept while the file is; a file
/// another program wrote or changed is read as it stands. A station's logo is the PNG beside its
/// file, put there by hand: nothing here looks one up.
/// </summary>
internal sealed class XspfRadioStations(string? directory) : IRadioStations, IDisposable
{
    internal const string Folder = "Radio";
    private const string IdPrefix = "ir-";
    private const string Extension = ".xspf";
    private const string LogoExtension = ".png";
    private static readonly XNamespace Xspf = "http://xspf.org/ns/0/";

    private readonly SemaphoreSlim _writing = new(1);

    public void Dispose() => _writing.Dispose();

    public async Task<IReadOnlyList<RadioStation>> GetAllAsync(CancellationToken cancellationToken)
    {
        if (directory is null || !Directory.Exists(directory))
        {
            return [];
        }

        var stations = new List<RadioStation>();
        foreach (var path in Directory.EnumerateFiles(directory, "*" + Extension))
        {
            if (IsStationName(Path.GetFileNameWithoutExtension(path))
                && await ReadAsync(path, cancellationToken).ConfigureAwait(false) is { } details)
            {
                var id = IdPrefix + Path.GetFileNameWithoutExtension(path);
                stations.Add(new(id, details, File.Exists(Path.ChangeExtension(path, LogoExtension)) ? id : null));
            }
        }

        return stations.OrderBy(station => station.Details.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task AddAsync(RadioStationDetails details, CancellationToken cancellationToken)
    {
        await _writing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteAsync(Guid.CreateVersion7().ToString("n"), details, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writing.Release();
        }
    }

    public async Task<bool> UpdateAsync(string stationId, RadioStationDetails details, CancellationToken cancellationToken)
    {
        await _writing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (PathOf(stationId) is not { } path || !File.Exists(path))
            {
                return false;
            }

            await WriteAsync(Path.GetFileNameWithoutExtension(path), details, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _writing.Release();
        }
    }

    public async Task<bool> DeleteAsync(string stationId, CancellationToken cancellationToken)
    {
        await _writing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (PathOf(stationId) is not { } path || !File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            File.Delete(Path.ChangeExtension(path, LogoExtension));
            return true;
        }
        finally
        {
            _writing.Release();
        }
    }

    // The id comes from a client: nothing but a file's own name may get through to the disk.
    private string? PathOf(string stationId) =>
        directory is not null && stationId.StartsWith(IdPrefix, StringComparison.Ordinal)
        && IsStationName(stationId[IdPrefix.Length..])
            ? Path.Combine(directory, stationId[IdPrefix.Length..] + Extension)
            : null;

    /// <summary>Where a station's logo would lie under the music root, or null for an id that names no file.</summary>
    internal static string? LogoPathOf(string stationId) =>
        stationId.StartsWith(IdPrefix, StringComparison.Ordinal) && IsStationName(stationId[IdPrefix.Length..])
            ? Path.Combine(Folder, stationId[IdPrefix.Length..] + LogoExtension)
            : null;

    private static bool IsStationName(string name) =>
        name.Length > 0 && !name.StartsWith('.') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private async Task WriteAsync(string name, RadioStationDetails details, CancellationToken cancellationToken)
    {
        if (directory is null)
        {
            throw new InvalidOperationException("Stations are kept in the first music root, and there is none.");
        }

        Directory.CreateDirectory(directory);
        var document = new XDocument(
            new XElement(
                Xspf + "playlist",
                new XAttribute("version", "1"),
                new XElement(
                    Xspf + "trackList",
                    new XElement(
                        Xspf + "track",
                        new XElement(Xspf + "title", details.Name),
                        new XElement(Xspf + "location", details.StreamUrl),
                        details.HomePageUrl is null ? null : new XElement(Xspf + "info", details.HomePageUrl)))));

        // Whole or not at all: a reader never meets half a file, and a dot hides it from the scan.
        var temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("n") + ".tmp");
        using (var stream = File.Create(temporary))
        {
            await document.SaveAsync(stream, SaveOptions.None, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporary, Path.Combine(directory, name + Extension), overwrite: true);
    }

    private static async Task<RadioStationDetails?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        XDocument document;
        using (var stream = File.OpenRead(path))
        {
            try
            {
                document = await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken).ConfigureAwait(false);
            }
            catch (XmlException)
            {
                // Somebody's half-edited file is not a reason to list nothing.
                return null;
            }
        }

        var track = document.Root?.Element(Xspf + "trackList")?.Element(Xspf + "track");
        var name = track?.Element(Xspf + "title")?.Value;
        var streamUrl = track?.Element(Xspf + "location")?.Value;
        var homePage = track?.Element(Xspf + "info")?.Value;
        return name is { Length: > 0 } && IsWebAddress(streamUrl)
            ? new(name, streamUrl, IsWebAddress(homePage) ? homePage : null)
            : null;
    }

    private static bool IsWebAddress([NotNullWhen(true)] string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
}
