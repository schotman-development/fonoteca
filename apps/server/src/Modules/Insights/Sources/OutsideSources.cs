using Fonoteca.Sdk;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Insights.Sources;

/// <summary>
/// Asks the services about one artist or album and puts the answers together: MusicBrainz and Wikipedia
/// first, and only where they have no text the sources plugins added, in the order given, the first one
/// with text winning along with its own link. Where none has text and one could not be asked, the ask is
/// unavailable rather than answered with nothing.
/// </summary>
internal sealed partial class OutsideSources(
    MusicBrainz musicBrainz,
    Wikipedia wikipedia,
    IReadOnlyList<IFactSource> plugins,
    ILogger<OutsideSources> log)
{
    /// <summary>Throws <see cref="SourceUnavailableException"/> where MusicBrainz or Wikipedia could not answer.</summary>
    public async Task<(string? Biography, string? Url)> AskAboutArtistAsync(
        Guid artistId,
        CancellationToken cancellationToken)
    {
        var entry = await musicBrainz.GetArtistAsync(artistId, cancellationToken).ConfigureAwait(false);
        var article = await ArticleAsync(entry?.WikidataId, cancellationToken).ConfigureAwait(false);
        var own = (article?.Text ?? entry?.Annotation, article?.Url);
        return !string.IsNullOrWhiteSpace(own.Item1)
            ? own
            : await FromPluginsAsync(source => source.AskAboutArtistAsync(artistId, cancellationToken), own, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The article is the release group's, which is where MusicBrainz links one.</summary>
    public async Task<(string? Notes, string? Url)> AskAboutAlbumAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        var release = await musicBrainz.GetReleaseAsync(releaseId, cancellationToken).ConfigureAwait(false);
        var group = release?.ReleaseGroupId is { } groupId
            ? await musicBrainz.GetReleaseGroupAsync(Guid.Parse(groupId), cancellationToken).ConfigureAwait(false)
            : null;
        var article = await ArticleAsync(group?.WikidataId, cancellationToken).ConfigureAwait(false);
        var own = (article?.Text ?? group?.Annotation ?? release?.Annotation, article?.Url);
        return !string.IsNullOrWhiteSpace(own.Item1)
            ? own
            : await FromPluginsAsync(source => source.AskAboutAlbumAsync(releaseId, cancellationToken), own, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(string?, string?)> FromPluginsAsync(
        Func<IFactSource, Task<FactAnswer?>> ask,
        (string?, string?) fallback,
        CancellationToken cancellationToken)
    {
        var anyFailed = false;
        foreach (var source in plugins)
        {
            try
            {
                if (await ask(source).ConfigureAwait(false) is { Text: { } text } answer && !string.IsNullOrWhiteSpace(text))
                {
                    return (Texts.Clean(text), WebAddress(answer.Url));
                }
            }
            catch (FactSourceUnavailableException unavailable)
            {
                // One source down is not worth the others' answers: it is said, and the next may have them.
                SourceSkipped(log, source.GetType().Name, unavailable.Message);
                anyFailed = true;
            }
        }

        // Where nothing answered and one could not be asked, "nothing" would be kept for a week: it is not an answer.
        return anyFailed ? throw new SourceUnavailableException("A plugin's source could not be asked") : fallback;
    }

    /// <summary>A link a client shows is a web address, whatever a plugin says.</summary>
    private static string? WebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme is "http" or "https" ? address.AbsoluteUri : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "A plugin's fact source {Source} was skipped: {Reason}")]
    private static partial void SourceSkipped(ILogger log, string source, string reason);

    private async Task<WikipediaSummary?> ArticleAsync(string? wikidataId, CancellationToken cancellationToken) =>
        wikidataId is null ? null : await wikipedia.FindAsync(wikidataId, cancellationToken).ConfigureAwait(false);
}
