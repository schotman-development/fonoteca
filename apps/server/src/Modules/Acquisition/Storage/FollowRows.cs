namespace Fonoteca.Acquisition.Storage;

internal sealed class FollowRow
{
    public string AccountId { get; set; } = "";

    /// <summary>The name folded, so one artist is one row however it is spelled.</summary>
    public string Key { get; set; } = "";

    public string Name { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

/// <summary>What one provider answered when asked for an artist's albums; it is the same for every account.</summary>
internal sealed class SearchRow
{
    public string ArtistKey { get; set; } = "";
    public string ProviderId { get; set; } = "";

    /// <summary>When the provider last answered; null where it has not yet.</summary>
    public DateTimeOffset? Answered { get; set; }

    public string ResultsJson { get; set; } = "[]";

    /// <summary>Why the latest ask failed; the earlier answer is kept beside it.</summary>
    public string? Problem { get; set; }
}

/// <summary>An album an account does not want to be told is missing.</summary>
internal sealed class DismissedRow
{
    public string AccountId { get; set; } = "";
    public string ArtistKey { get; set; } = "";
    public string TitleKey { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

/// <summary>An album an account asked for by name, whether or not an artist it follows made it.</summary>
internal sealed class WantRow
{
    public string AccountId { get; set; } = "";
    public string ArtistKey { get; set; } = "";
    public string TitleKey { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Title { get; set; } = "";
    public int? Year { get; set; }

    /// <summary>The MusicBrainz release group, where the person's screen knew it.</summary>
    public string? ReleaseGroupId { get; set; }

    public DateTimeOffset At { get; set; }
}
