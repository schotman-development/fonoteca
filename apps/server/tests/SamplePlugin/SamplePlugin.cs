using Fonoteca.Sdk;
using Fonoteca.Sdk.Downloads;

namespace SamplePlugin;

public sealed class SamplePlugin : IPlugin
{
    public string Id => "sample";

    public string Name => "Sample";

    public IReadOnlyList<PluginSetting> Settings { get; } =
    [
        new PluginSetting("greeting", "What it says"),
        new PluginSetting("token", "A token", IsSecret: true),
    ];

    public void Register(IPluginRegistration registration)
    {
        registration.AddDownloadProvider(new SampleProvider(registration.Settings));
        registration.AddFactSource(new SampleSource(registration.Settings));
    }
}

internal sealed class SampleSource(IPluginSettings settings) : IFactSource
{
    public Task<FactAnswer?> AskAboutArtistAsync(Guid musicBrainzArtistId, CancellationToken cancellationToken) =>
        settings.GetValue("greeting") switch
        {
            "boom" => throw new InvalidOperationException("The plugin broke"),
            { } greeting => Task.FromResult<FactAnswer?>(new FactAnswer(greeting, "https://example.test/artist")),
            null => Task.FromResult<FactAnswer?>(null),
        };

    public Task<FactAnswer?> AskAboutAlbumAsync(Guid musicBrainzReleaseId, CancellationToken cancellationToken) =>
        Task.FromResult<FactAnswer?>(null);
}

internal sealed class SampleProvider(IPluginSettings settings) : IDownloadProvider
{
    public Task<ProviderInfo> GetInfoAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new ProviderInfo("sample", "Sample", "1", false, settings.GetValue("token") is not null, true));

    public Task<IReadOnlyList<OfferedAlbumSummary>> SearchAsync(string query, int limit, CancellationToken cancellationToken) =>
        query == "boom"
            ? throw new InvalidOperationException("The plugin broke")
            : Task.FromResult<IReadOnlyList<OfferedAlbumSummary>>([new OfferedAlbumSummary("a1", query, "Nobody", null, 1, null, new OfferedQuality(true))]);

    public Task<OfferedAlbum?> FindAlbumAsync(string albumId, CancellationToken cancellationToken) => Task.FromResult<OfferedAlbum?>(null);

    public Task<string> StartAsync(string albumId, IReadOnlyList<string>? trackIds, CancellationToken cancellationToken) => Task.FromResult("d1");

    public Task<PreparationStatus> GetStatusAsync(string downloadId, CancellationToken cancellationToken) =>
        Task.FromResult(new PreparationStatus(PreparationStates.Ready, 1, null, []));

    public Task<long> FetchTrackAsync(string downloadId, string trackId, string destination, CancellationToken cancellationToken) =>
        throw new ProviderException("Not on offer", ProviderFailure.NotFound);

    public Task ForgetAsync(string downloadId, CancellationToken cancellationToken) => Task.CompletedTask;
}
