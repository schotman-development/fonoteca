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
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Updated { get; set; }

    public DownloadJob ToJob() =>
        new(Id, ProviderId, AlbumId, Artist, Title, State, Progress, Message, Held, FiledTo, Created, Updated);
}
