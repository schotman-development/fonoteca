using System.Globalization;

namespace Fonoteca.Library.Enrichment;

/// <summary>What an enrich run found, in the sentence the activity log keeps.</summary>
internal static class EnrichmentSummary
{
    public static string Sentence(long asked, long unknown)
    {
        var count = asked.ToString("N0", CultureInfo.InvariantCulture);
        return unknown == 0
            ? $"Asked MusicBrainz about {count} artists and albums: all known"
            : $"Asked MusicBrainz about {count} artists and albums: {unknown.ToString("N0", CultureInfo.InvariantCulture)} unknown to it";
    }
}
