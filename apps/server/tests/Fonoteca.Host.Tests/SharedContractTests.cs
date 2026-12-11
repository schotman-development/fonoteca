using Fonoteca.Acquisition.Download;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Kernel.NeedsYou;
using Fonoteca.Plugins;

namespace Fonoteca.Host.Tests;

public sealed class SharedContractTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private sealed class Jobs(string pass, bool stops) : IJobSource
    {
        public Task<IReadOnlyList<JobProgress>> GetProgressAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<JobProgress>>([new JobProgress(pass, JobState.Running)]);

        public Task<bool> CancelAsync(string name, CancellationToken cancellationToken) => Task.FromResult(stops && name == pass);
    }

    private sealed class Needs(NeedKind kind, int count) : INeedsYouSource
    {
        public Task<IReadOnlyList<NeedCount>> CountAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<NeedCount>>([new(kind, count)]);
    }

    private sealed class Plugins(params PluginView[] views) : IPlugins
    {
        public Task<IReadOnlyList<PluginView>> GetAllAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PluginView>>(views);

        public Task<bool> SetEnabledAsync(string pluginId, bool isEnabled, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SettingsOutcome> SetSettingsAsync(string pluginId, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task PassesOfSeveralSourcesMeetInOneFlowAndCancelGoesToTheSourceThatCan()
    {
        var passes = new PassesFromModules([new Jobs("Scan", false), new Jobs("Probe", true)]);

        var flow = await passes.GetAsync(Cancel);

        Assert.Equal(PassState.Running, flow.Steps[0].State);
        Assert.Equal(PassState.Running, flow.Steps[4].State);
        Assert.Equal(PassState.NotAvailable, flow.Steps[1].State);
        Assert.False(await passes.CancelAsync("Scan", Cancel));
        Assert.True(await passes.CancelAsync("Probe", Cancel));
    }

    [Fact]
    public async Task NeedsYouWithNoSourceIsZeroInEveryKind()
    {
        var empty = await new NeedsYouFromModules([]).CountAsync(Cancel);
        var some = await new NeedsYouFromModules([new Needs(NeedKind.Damaged, 1), new Needs(NeedKind.Damaged, 2)]).CountAsync(Cancel);

        Assert.Equal(0, empty.Total);
        Assert.Equal(Enum.GetValues<NeedKind>().Length, empty.Kinds.Count);
        Assert.Equal(3, some.Total);
    }

    [Fact]
    public async Task AProviderHasItsSecretWhenATokenOrEverySecretSettingIsSet()
    {
        var acquisition = new AcquisitionOptions();
        acquisition.Providers["http-set"] = new ProviderOptions { Url = "http://x", Token = "t" };
        acquisition.Providers["http-unset"] = new ProviderOptions { Url = "http://x" };
        var plugins = new Plugins(
            new PluginView("a", "a", "A", null, true, [new SettingView("t", "T", true, true, null), new SettingView("u", "U", true, false, null)]),
            new PluginView("b", "b", "B", null, true, [new SettingView("t", "T", true, true, null)]),
            new PluginView("c", "c", "C", null, true, [new SettingView("g", "G", false, false, null)]),
            new PluginView("Broken", null, null, "No assembly", false, []));

        var facts = await new SystemFactsFromHost(new SystemOptions(), acquisition, plugins).GetAsync(Cancel);

        Assert.False(facts.FileWritesAllowed);
        Assert.Equal(
            [("http-set", true), ("http-unset", false), ("a", false), ("b", true)],
            facts.ProviderSecrets.Select(secret => (secret.ProviderId, secret.IsSet)));
    }
}
