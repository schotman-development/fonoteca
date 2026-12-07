namespace Fonoteca.Insights.Sources;

/// <summary>Asks every service about one artist or album and puts the answers together.</summary>
internal sealed class OutsideSources(MusicBrainz musicBrainz, Wikipedia wikipedia, SimilarArtists similarArtists)
{
    /// <summary>Throws <see cref="SourceUnavailableException"/> where any service could not answer.</summary>
    public async Task<(string? Biography, string? Url, IReadOnlyList<SimilarArtistFact> Similar)> AskAboutArtistAsync(
        Guid artistId,
        CancellationToken cancellationToken)
    {
        var entry = await musicBrainz.GetArtistAsync(artistId, cancellationToken).ConfigureAwait(false);
        var article = await ArticleAsync(entry?.WikidataId, cancellationToken).ConfigureAwait(false);
        var similar = await similarArtists.FindAsync(artistId, cancellationToken).ConfigureAwait(false);
        return (article?.Text ?? entry?.Annotation, article?.Url, similar);
    }

    /// <summary>The article is the release group's, which is where MusicBrainz links one.</summary>
    public async Task<(string? Notes, string? Url)> AskAboutAlbumAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        var release = await musicBrainz.GetReleaseAsync(releaseId, cancellationToken).ConfigureAwait(false);
        var group = release?.ReleaseGroupId is { } groupId
            ? await musicBrainz.GetReleaseGroupAsync(Guid.Parse(groupId), cancellationToken).ConfigureAwait(false)
            : null;
        var article = await ArticleAsync(group?.WikidataId, cancellationToken).ConfigureAwait(false);
        return (article?.Text ?? group?.Annotation ?? release?.Annotation, article?.Url);
    }

    private async Task<WikipediaSummary?> ArticleAsync(string? wikidataId, CancellationToken cancellationToken) =>
        wikidataId is null ? null : await wikipedia.FindAsync(wikidataId, cancellationToken).ConfigureAwait(false);
}
