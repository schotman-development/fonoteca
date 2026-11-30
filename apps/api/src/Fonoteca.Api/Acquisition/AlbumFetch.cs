using System.Text.RegularExpressions;
using Fonoteca.Api.Configuration;
using Fonoteca.Api.Logging;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Acquisition;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Download.Contract;
using Microsoft.Extensions.Options;

namespace Fonoteca.Api.Acquisition;

/// <summary>
/// Copies the tracks a provider has prepared into the library.
/// </summary>
/// <remarks>
/// <b>The disk half of a download, and nothing about any provider.</b> What a
/// provider does to get a track ready (sign a URL, run yt-dlp, wait for a
/// torrent) is its own; this is the part that decides where bytes may land and
/// when a file counts as whole. It runs under <c>LibraryWorkGate</c>, from the
/// worker, one album at a time — two runs of one album write the same paths and
/// the loser corrupts the winner's files.
///
/// <b>Whole means arrived.</b> Bytes go to a <c>.part</c> sibling, whose
/// extension <c>AudioFormats</c> does not recognise, and the final name exists
/// only after the body is checked against the <c>Content-Length</c> the provider
/// stated and atomically renamed. A scan therefore only ever sees whole files.
/// A FLAC truncated to a quarter of its bytes reads back at its original
/// duration and 3 kbps, typed lossless: this library has paid for that once.
///
/// <b>A provider's names are never paths.</b> Every segment is built by
/// <see cref="StagedFileName"/>, the extension must be a catalogued audio one,
/// and <see cref="Contained"/> refuses anything that still resolves outside the
/// library root — a check that only holds while the sanitiser is correct stops
/// holding the day it is edited.
/// </remarks>
public sealed partial class AlbumFetch(
    IOptions<FonotecaOptions> options,
    IClock clock,
    ILogger<AlbumFetch> logger)
{
    /// <summary>Suffix on a file still being written.</summary>
    private const string PartialSuffix = ".part";

    private const int CopyBufferBytes = 128 * 1024;

    /// <summary>
    /// Where a download meant to replace an album is fetched, library-relative.
    /// </summary>
    /// <remarks>
    /// Inside the library root, so moving the files into the album's folder is
    /// a rename on one filesystem; and a dot-folder, which the scan's walk skips
    /// as hidden, so a replacement half-fetched or refused is never catalogued
    /// beside the album it was meant to replace. One folder per provider album,
    /// so an interrupted replacement resumes like any other download.
    /// </remarks>
    public const string ReplacementArea = ".fonoteca-downloads";

    /// <summary>How long a replacement left in the hidden area to resume is kept for.</summary>
    private static readonly TimeSpan ResumeKept = TimeSpan.FromDays(7);

    [GeneratedRegex("^[a-z0-9]{1,5}$")]
    private static partial Regex ExtensionShape();

    /// <summary>The library-relative folder an album's tracks land in.</summary>
    public static string FolderFor(OfferedAlbum album, bool replacing) =>
        replacing
            ? $"{ReplacementArea}/{StagedFileName.Segment(album.ProviderId)}-{StagedFileName.Segment(album.Id)}"
            : $"{StagedFileName.Segment(album.Artist)}/{StagedFileName.Segment(album.Title)}";

    /// <summary>Copies every prepared track of an album into its folder.</summary>
    /// <param name="onlyTrackId">The one track a single-track download fetches.</param>
    /// <exception cref="ProviderRejectedException">The provider refused for a reason that is not about one track; the album stops.</exception>
    public async Task<AlbumDownload> FetchAsync(
        DownloadProviderClient provider,
        string downloadId,
        DownloadStatusBody status,
        OfferedAlbum album,
        bool replacing,
        string? onlyTrackId,
        CancellationToken cancellationToken)
    {
        var root = LibraryRoot(options.Value);
        var folder = FolderFor(album, replacing);

        // The replacement area holds nothing but this album's own tracks.
        if (!replacing) RefuseToMergeEditions(root, folder, album);
        else SweepReplacementArea(root, folder);

        var wanted = onlyTrackId is null
            ? album.Tracks
            : [.. album.Tracks.Where(track => track.Id == onlyTrackId)];

        if (wanted.Count == 0)
        {
            throw new ProviderRejectedException(provider.Name, $"Album {album.Id} has no track {onlyTrackId}.");
        }

        var served = status.Tracks.ToDictionary(track => track.Id, StringComparer.Ordinal);
        var results = new List<TrackDownload>(wanted.Count);
        var downloaded = 0;

        foreach (var track in wanted)
        {
            if (!track.Available || !served.TryGetValue(track.Id, out var prepared) || prepared.State == TrackStates.Skipped)
            {
                results.Add(TrackDownload.Skipped(
                    track,
                    served.GetValueOrDefault(track.Id)?.Reason ?? $"{provider.Name} does not offer this track."));
                continue;
            }

            if (prepared.State != TrackStates.Ready)
            {
                results.Add(TrackDownload.Failed(track, prepared.Reason ?? $"{provider.Name} could not prepare this track."));
                continue;
            }

            try
            {
                var result = await CopyTrackAsync(provider, downloadId, root, folder, album, track, prepared, cancellationToken)
                    .ConfigureAwait(false);

                results.Add(result);
                if (result.Outcome == TrackOutcome.Downloaded) downloaded++;
            }
            catch (Exception cause) when (cause is ProviderUnavailableException or HttpIOException)
            {
                // One track failing does not fail the album — eleven of twelve
                // is worth having, and the response says which. HttpIOException
                // is the connection closing part-way through a body; an
                // IOException would otherwise be reported as a disk failure.
                Log.TrackNotDownloaded(logger, provider.Id, track.Id, album.Id, cause);
                results.Add(TrackDownload.Failed(track, cause.Message));
            }
            catch (TrackNotOfferedException cause)
            {
                results.Add(TrackDownload.Skipped(track, cause.Message));
            }
            catch (ProviderRejectedException cause)
            {
                // Stops the album on the first one. A rejection that is not
                // track-specific means a human has to change something — a wrong
                // secret, an expired token — and retrying is pure waste: a real
                // 178-track box set once sent 178 doomed signed requests and
                // reported 178 tracks each unavailable, from one setting.
                Log.AlbumAbandoned(logger, provider.Id, album.Id, results.Count, cause);
                throw;
            }
        }

        Log.AlbumDownloaded(logger, provider.Id, album.Id, downloaded, wanted.Count, folder);

        return new AlbumDownload(
            provider.Id,
            album.Id,
            album.Title,
            album.Artist,
            folder,
            downloaded,
            album.TrackCount,
            clock.UtcNow,
            results);
    }

    private static async Task<TrackDownload> CopyTrackAsync(
        DownloadProviderClient provider,
        string downloadId,
        string root,
        string folder,
        OfferedAlbum album,
        OfferedTrack track,
        DownloadTrackBody prepared,
        CancellationToken cancellationToken)
    {
        var extension = (prepared.Extension ?? string.Empty).TrimStart('.').ToLowerInvariant();

        if (!ExtensionShape().IsMatch(extension) || !AudioFormats.IsAudioFile("x." + extension))
        {
            throw new ProviderUnavailableException(
                provider.Name, $"{provider.Name} named '{prepared.Extension}' as the format of '{track.Title}', which is not audio this library catalogues.");
        }

        // Before the transfer, not after: a track already in the folder costs a
        // stat. That is the whole resume story — an album whose fourth track
        // failed is asked for again and the first three are skipped.
        if (Existing(root, folder, album, track) is { } there)
        {
            return TrackDownload.Skipped(track, "Already in the library folder.") with { Path = there };
        }

        var relative = Named(folder, album, track, extension);
        var target = Contained(root, relative);

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        var partial = target + PartialSuffix;
        long written;
        long declared;

        using (var response = await provider.OpenTrackAsync(downloadId, track.Id, cancellationToken).ConfigureAwait(false))
        {
            declared = response.Content.Headers.ContentLength!.Value;

            var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

            await using (source.ConfigureAwait(false))
            {
                // Create, so a .part left by a crash is overwritten rather than
                // appended to. One import runs at a time, so no live one owns it.
                var file = new FileStream(
                    partial, FileMode.Create, FileAccess.Write, FileShare.None, CopyBufferBytes, FileOptions.Asynchronous);

                await using (file.ConfigureAwait(false))
                {
                    await source.CopyToAsync(file, CopyBufferBytes, cancellationToken).ConfigureAwait(false);
                    written = file.Length;
                }
            }
        }

        // HttpClient already throws on a body cut short of a stated length — but
        // the provider is a program somebody wrote, and a short file renamed to
        // a name this class documents as meaning "complete" is the failure that
        // puts a broken file where a scan will adopt it. Refusing costs one
        // re-request.
        if (written != declared)
        {
            File.Delete(partial);

            throw new ProviderUnavailableException(
                provider.Name,
                $"{provider.Name} sent {written} bytes of a {declared}-byte track ({track.Title}). "
                + "The transfer was cut short; nothing was kept.");
        }

        // The rename is what makes the final name mean "complete".
        File.Move(partial, target);

        return new TrackDownload(
            track.Id, track.Disc, track.Position, track.Title,
            TrackOutcome.Downloaded, relative, written, DownloadProviderClient.Quality(prepared.Quality), null);
    }

    private static string Named(string folder, OfferedAlbum album, OfferedTrack track, string extension) =>
        $"{folder}/" + Path.GetFileName(StagedFileName.For(
            album.Artist, album.Title, track.Disc, track.Position, track.Title, extension, album.DiscCount));

    /// <summary>A track's file name without its extension: what a resume compares, since the container is the provider's.</summary>
    private static string Stem(OfferedAlbum album, OfferedTrack track) =>
        Path.GetFileNameWithoutExtension(Named("_", album, track, "x"));

    /// <summary>The library-relative path of this track if the folder already holds it in any audio container.</summary>
    private static string? Existing(string root, string folder, OfferedAlbum album, OfferedTrack track)
    {
        var directory = Contained(root, folder);

        if (!Directory.Exists(directory)) return null;

        var stem = Stem(album, track);

        var found = Directory.EnumerateFiles(directory)
            .FirstOrDefault(path => AudioFormats.IsAudioFile(path)
                && string.Equals(Path.GetFileNameWithoutExtension(path), stem, StringComparison.OrdinalIgnoreCase));

        return found is null ? null : $"{folder}/{Path.GetFileName(found)}";
    }

    /// <summary>Absolute path for a library-relative one, refusing anything outside the root.</summary>
    private static string Contained(string root, string relative)
    {
        var absolute = Path.GetFullPath(Path.Combine(root, relative));

        return absolute.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? absolute
            : throw new UnauthorizedAccessException($"'{relative}' resolves outside the library root.");
    }

    /// <summary>
    /// Refuses a download that would merge two editions into one folder.
    /// </summary>
    /// <remarks>
    /// <c>Artist/Album</c> is not unique across editions — a remaster and its
    /// original often share it — so downloading over an album already held
    /// silently produces one directory containing two rips, which every later
    /// pass then reads as a single very strange album. Re-downloading the SAME
    /// album is not a collision: it is how an interrupted download resumes. So
    /// the test is "does the folder hold audio this download would not
    /// produce", by name, in any container.
    /// </remarks>
    private static void RefuseToMergeEditions(string root, string folder, OfferedAlbum album)
    {
        var directory = Contained(root, folder);

        if (!Directory.Exists(directory)) return;

        var expected = album.Tracks.Select(track => Stem(album, track)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var strangers = Audio(directory)
            .Where(name => !expected.Contains(Path.GetFileNameWithoutExtension(name)))
            .Take(3)
            .ToArray();

        if (strangers.Length == 0) return;

        throw new ProviderRejectedException(
            album.ProviderId,
            $"'{folder}' already holds audio this album does not list (for example "
            + $"{string.Join(", ", strangers)}). Downloading would merge two editions into one "
            + "folder, which nothing downstream could tell apart afterwards. Move or rename what "
            + "is there first.");
    }

    /// <summary>
    /// Replacements left in the hidden area that nobody has resumed in a week.
    /// Hidden, so nothing else would ever clear them.
    /// </summary>
    private void SweepReplacementArea(string root, string current)
    {
        var area = Contained(root, ReplacementArea);

        if (!Directory.Exists(area)) return;

        var cutoff = clock.UtcNow - ResumeKept;
        var mine = Contained(root, current);

        foreach (var fetched in Directory.EnumerateDirectories(area))
        {
            if (fetched == mine) continue;

            var touched = Directory.EnumerateFiles(fetched, "*", SearchOption.AllDirectories)
                .Select(File.GetLastWriteTimeUtc)
                .Append(Directory.GetLastWriteTimeUtc(fetched))
                .Max();

            if (touched < cutoff.UtcDateTime) Directory.Delete(fetched, recursive: true);
        }
    }

    /// <summary>Removes what a replacing download of this album fetched into the hidden area.</summary>
    public void Discard(OfferedAlbum album)
    {
        ArgumentNullException.ThrowIfNull(album);

        var root = LibraryRoot(options.Value);
        var fetched = Contained(root, FolderFor(album, replacing: true));

        if (Directory.Exists(fetched)) Directory.Delete(fetched, recursive: true);

        var area = Contained(root, ReplacementArea);
        if (Directory.Exists(area) && !Directory.EnumerateFileSystemEntries(area).Any()) Directory.Delete(area);
    }

    /// <summary>
    /// Whether a library folder is an interrupted download of this very album:
    /// only its own tracks, by name, and not all of them.
    /// </summary>
    /// <remarks>
    /// Asked before a folder is taken for an album to replace, because a scan
    /// between two attempts catalogues the first attempt's tracks — and asking
    /// again is how a download resumes. The container is not asked: it is the
    /// provider's to choose, so the name alone says whose a file is.
    /// </remarks>
    public bool IsInterrupted(string folder, OfferedAlbum album)
    {
        ArgumentNullException.ThrowIfNull(album);

        var directory = Contained(LibraryRoot(options.Value), folder);

        if (!Directory.Exists(directory)) return false;

        var names = Audio(directory).ToList();
        var expected = album.Tracks.Select(track => Stem(album, track)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return names.Count > 0
            && names.All(name => expected.Contains(Path.GetFileNameWithoutExtension(name)))
            && names.Count < album.AvailableTracks;
    }

    private static IEnumerable<string> Audio(string directory) =>
        Directory
            .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(AudioFormats.IsAudioFile)
            .Select(Path.GetFileName)
            .OfType<string>();

    internal static string LibraryRoot(FonotecaOptions config)
    {
        if (string.IsNullOrWhiteSpace(config.LibraryPath))
        {
            throw new ProviderRejectedException(
                "Fonoteca",
                "No library path is configured. Set Fonoteca:LibraryPath — downloads are written into it directly.");
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(config.LibraryPath));
    }
}
