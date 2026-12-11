namespace Fonoteca.Acquisition.Download;

/// <summary>Where downloads wait and land, and which services they come from.</summary>
public sealed class AcquisitionOptions
{
    /// <summary>
    /// Where a download is fetched to before it is filed. It lies outside every music root, or a scan
    /// would index an album that is still arriving.
    /// </summary>
    public string InboxPath { get; set; } = "";

    /// <summary>
    /// Where the files of an album a download replaces are put, a folder per download. It lies outside
    /// every music root, or a scan would index what was replaced. Empty: replacing is refused.
    /// </summary>
    public string ReplacedPath { get; set; } = "";

    /// <summary>The music root albums are filed in; the first one where it is not set.</summary>
    public int? TargetRootId { get; set; }

    /// <summary>The download providers, by the id that names them in a request.</summary>
    public IDictionary<string, ProviderOptions> Providers { get; } = new Dictionary<string, ProviderOptions>();

    /// <summary>How long a provider may go without any change in its preparation before the download fails.</summary>
    public TimeSpan PrepareTimeout { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>How often a preparing download is asked how far it is.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a failed or cancelled download stays in the list.</summary>
    public TimeSpan KeepEndedFor { get; set; } = TimeSpan.FromDays(7);
}

public sealed class ProviderOptions
{
    public string Url { get; set; } = "";

    /// <summary>Sent as a bearer token on every call; a provider refuses to start without one.</summary>
    public string Token { get; set; } = "";
}
