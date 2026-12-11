using Fonoteca.Acquisition.Download;

namespace Fonoteca.Acquisition.Storage;

internal sealed class DownloadRow
{
    public Guid Id { get; set; }
    public string ProviderId { get; set; } = "";
    public string AlbumId { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Title { get; set; } = "";

    /// <summary>The album as the provider described it when asked for, which names every file.</summary>
    public string AlbumJson { get; set; } = "";

    /// <summary>The tracks asked for; null is the whole album.</summary>
    public string[]? TrackIds { get; set; }

    public DownloadState State { get; set; }
    public double Progress { get; set; }
    public string? Message { get; set; }

    /// <summary>The provider's own id for the download, once it has started one.</summary>
    public string? ProviderDownloadId { get; set; }

    public string[] Held { get; set; } = [];
    public string? FiledTo { get; set; }

    /// <summary>The music root <see cref="FiledTo"/> is under.</summary>
    public int? FiledRootId { get; set; }

    /// <summary>The library's album for what was filed, once a scan has made one; found lazily.</summary>
    public string? FiledAlbumId { get; set; }

    public string? CoverUrl { get; set; }

    /// <summary>What the provider says it sells, as <c>FLAC 24/192</c>: a claim.</summary>
    public string? Format { get; set; }

    public int? Year { get; set; }
    public long BytesDone { get; set; }

    /// <summary>An estimate from durations until the provider has prepared the files, then their announced sizes.</summary>
    public long? BytesTotal { get; set; }

    public bool BytesTotalExact { get; set; }

    /// <summary>When this run of fetching began, and what was on disk then, so a resumed download's speed is its own.</summary>
    public DateTimeOffset? FetchStarted { get; set; }

    public long BytesBase { get; set; }

    /// <summary>The held album this download replaces, as it was when asked for; null for a new album.</summary>
    public string? ReplacesJson { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Updated { get; set; }

    public DownloadJob ToJob(DateTimeOffset now)
    {
        var replaces = ReplacedAlbum.Of(this);
        return new DownloadJob(
            Id,
            ProviderId,
            AlbumId,
            Artist,
            Title,
            State,
            Progress,
            Message,
            Held,
            FiledTo,
            Created,
            Updated,
            CoverUrl,
            Format,
            Year,
            BytesDone,
            BytesTotal,
            !BytesTotalExact,
            State == DownloadState.Fetching && BytesTotalExact && FetchStarted is { } started
                ? Eta.SecondsLeft(BytesDone - BytesBase, BytesTotal - BytesBase, now - started)
                : null,
            replaces?.AlbumId,
            replaces?.Format,
            FiledAlbumId);
    }
}
