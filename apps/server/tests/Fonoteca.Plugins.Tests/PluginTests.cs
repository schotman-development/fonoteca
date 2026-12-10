using Fonoteca.Plugins.Storage;
using Fonoteca.Sdk;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Plugins.Tests;

public sealed class PluginTests(Postgres postgres)
{
    private static readonly Guid SomeArtist = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static Dictionary<string, string?> Values(string name, string? value) =>
        new() { [name] = value };

    [Fact]
    public async Task LoadsWhatLoadsAndSaysWhyTheRestDidNot()
    {
        await using var harness = await PluginHarness.CreateAsync(postgres);

        var views = await harness.Plugins.GetAllAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Bad", "Empty", "SamplePlugin"], views.Select(view => view.Folder));
        Assert.NotNull(views[0].Error);
        Assert.Contains("Empty.dll", views[1].Error, StringComparison.Ordinal);
        Assert.Equal("sample", views[2].Id);
        Assert.False(views[2].IsEnabled);
        Assert.Equal(["greeting", "token"], views[2].Settings.Select(setting => setting.Name));
        Assert.Single(harness.Catalog.DownloadProviders);
        Assert.Single(harness.Catalog.FactSources);
    }

    [Fact]
    public async Task APluginIsSilentUntilEnabledAndThenAnswersAtOnce()
    {
        await using var harness = await PluginHarness.CreateAsync(postgres);
        var provider = harness.Catalog.DownloadProviders.Single().Provider;
        var source = harness.Catalog.FactSources.Single().Source;
        await harness.Plugins.SetSettingsAsync("sample", Values("greeting", "hello"), TestContext.Current.CancellationToken);

        Assert.Equal("The plugin is disabled", (await provider.GetInfoAsync(TestContext.Current.CancellationToken)).Problem);
        Assert.False((await provider.GetInfoAsync(TestContext.Current.CancellationToken)).CanDownload);
        await Assert.ThrowsAsync<ProviderException>(() => provider.SearchAsync("x", 5, TestContext.Current.CancellationToken));
        Assert.Null(await source.AskAboutArtistAsync(SomeArtist, TestContext.Current.CancellationToken));

        Assert.True(await harness.Plugins.SetEnabledAsync("sample", true, TestContext.Current.CancellationToken));

        Assert.True((await provider.GetInfoAsync(TestContext.Current.CancellationToken)).CanDownload);
        Assert.Equal("x", (await provider.SearchAsync("x", 5, TestContext.Current.CancellationToken)).Single().Title);
        Assert.Equal("hello", (await source.AskAboutArtistAsync(SomeArtist, TestContext.Current.CancellationToken))!.Text);
        Assert.False(await harness.Plugins.SetEnabledAsync("nothing", true, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task APluginReadsItsSettingsAtEveryCall()
    {
        await using var harness = await PluginHarness.CreateAsync(postgres);
        var source = harness.Catalog.FactSources.Single().Source;
        await harness.Plugins.SetEnabledAsync("sample", true, TestContext.Current.CancellationToken);

        await harness.Plugins.SetSettingsAsync("sample", Values("greeting", "one"), TestContext.Current.CancellationToken);
        Assert.Equal("one", (await source.AskAboutArtistAsync(SomeArtist, TestContext.Current.CancellationToken))!.Text);

        await harness.Plugins.SetSettingsAsync("sample", Values("greeting", "two"), TestContext.Current.CancellationToken);
        Assert.Equal("two", (await source.AskAboutArtistAsync(SomeArtist, TestContext.Current.CancellationToken))!.Text);

        await harness.Plugins.SetSettingsAsync("sample", Values("greeting", ""), TestContext.Current.CancellationToken);
        Assert.Null(await source.AskAboutArtistAsync(SomeArtist, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task APluginThatFailsIsReportedAsAProviderOrASourceThatFailed()
    {
        await using var harness = await PluginHarness.CreateAsync(postgres);
        await harness.Plugins.SetEnabledAsync("sample", true, TestContext.Current.CancellationToken);
        await harness.Plugins.SetSettingsAsync("sample", Values("greeting", "boom"), TestContext.Current.CancellationToken);

        var provider = await Assert.ThrowsAsync<ProviderException>(
            () => harness.Catalog.DownloadProviders.Single().Provider.SearchAsync("boom", 5, TestContext.Current.CancellationToken));
        var source = await Assert.ThrowsAsync<FactSourceUnavailableException>(
            () => harness.Catalog.FactSources.Single().Source.AskAboutArtistAsync(SomeArtist, TestContext.Current.CancellationToken));

        Assert.Contains("sample", provider.Message, StringComparison.Ordinal);
        Assert.Contains("sample", source.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASecretIsSealedInTheDatabaseNeverGivenBackAndKeptAcrossARestart()
    {
        await using var harness = await PluginHarness.CreateAsync(postgres);
        Assert.Equal(SettingsOutcome.Done, await harness.Plugins.SetSettingsAsync("sample", Values("token", "hunter2-secret"), TestContext.Current.CancellationToken));
        await harness.Plugins.SetSettingsAsync("sample", Values("greeting", "hi"), TestContext.Current.CancellationToken);

        var rows = await harness.RowsAsync();
        var token = rows.Single(row => row.Name == "token");
        Assert.Null(token.Value);
        Assert.False(System.Text.Encoding.UTF8.GetString(token.SealedValue!).Contains("hunter2", StringComparison.Ordinal));
        Assert.Equal("hi", rows.Single(row => row.Name == "greeting").Value);

        var view = (await harness.Plugins.GetAllAsync(TestContext.Current.CancellationToken)).Single(plugin => plugin.Id == "sample");
        var shown = view.Settings.Single(setting => setting.Name == "token");
        Assert.True(shown.IsSet);
        Assert.Null(shown.Value);

        await harness.RestartAsync();

        var provider = harness.Catalog.DownloadProviders.Single().Provider;
        await harness.Plugins.SetEnabledAsync("sample", true, TestContext.Current.CancellationToken);
        Assert.True((await provider.GetInfoAsync(TestContext.Current.CancellationToken)).Configured);
    }

    [Fact]
    public async Task AWrongKeyAtStartLeavesTheSecretUnsetSaysSoAndKeepsTheRow()
    {
        await using var harness = await PluginHarness.CreateAsync(postgres);
        var cancellation = TestContext.Current.CancellationToken;
        await harness.Plugins.SetSettingsAsync("sample", Values("token", "kept"), cancellation);

        await harness.RestartAsync(Convert.ToBase64String(new byte[32].Select(_ => (byte)7).ToArray()));

        var view = (await harness.Plugins.GetAllAsync(cancellation)).Single(plugin => plugin.Id == "sample");
        Assert.Contains("'token'", view.Error, StringComparison.Ordinal);
        Assert.False(view.Settings.Single(setting => setting.Name == "token").IsSet);
        Assert.Single(await harness.RowsAsync(), row => row.Name == "token");

        await harness.RestartAsync();

        var restored = (await harness.Plugins.GetAllAsync(cancellation)).Single(plugin => plugin.Id == "sample");
        Assert.Null(restored.Error);
        Assert.True(restored.Settings.Single(setting => setting.Name == "token").IsSet);
    }

    [Fact]
    public async Task RefusesWhatItCannotKeepSafely()
    {
        await using var withoutKey = await PluginHarness.CreateAsync(postgres, withKey: false);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Equal(SettingsOutcome.NoSecretKey, await withoutKey.Plugins.SetSettingsAsync("sample", Values("token", "x"), cancellation));
        Assert.Equal(SettingsOutcome.Done, await withoutKey.Plugins.SetSettingsAsync("sample", Values("token", null), cancellation));
        Assert.Equal(SettingsOutcome.Done, await withoutKey.Plugins.SetSettingsAsync("sample", Values("greeting", "plain"), cancellation));
        Assert.Equal(SettingsOutcome.UnknownSetting, await withoutKey.Plugins.SetSettingsAsync("sample", Values("other", "x"), cancellation));
        Assert.Equal(SettingsOutcome.InvalidValue, await withoutKey.Plugins.SetSettingsAsync("sample", Values("greeting", "a\0b"), cancellation));
        Assert.Equal(SettingsOutcome.InvalidValue, await withoutKey.Plugins.SetSettingsAsync("sample", Values("greeting", new string('x', 4097)), cancellation));
        Assert.Equal(SettingsOutcome.NoSuchPlugin, await withoutKey.Plugins.SetSettingsAsync("nothing", Values("greeting", "x"), cancellation));
        Assert.DoesNotContain(await withoutKey.RowsAsync(), row => row.Name == "token");
    }

    [Fact]
    public void ASealedValueOpensOnlyForTheSettingItWasSealedFor()
    {
        var vault = new SettingsVault(new byte[32]);
        var sealedValue = vault.Seal("sample", "token", "secret");

        Assert.Equal("secret", vault.Open("sample", "token", sealedValue));
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => vault.Open("sample", "other", sealedValue));
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => vault.Open("another", "token", sealedValue));
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => new SettingsVault(new byte[32].Select(_ => (byte)1).ToArray()).Open("sample", "token", sealedValue));
    }

    [Theory]
    [InlineData("not base64!")]
    [InlineData("AAAA")]
    public void AKeyThatIsNotThirtyTwoBytesAsBase64IsRefused(string key) =>
        Assert.Throws<InvalidOperationException>(() => new PluginsOptions { SecretKey = key }.ReadSecretKey());

    [Fact]
    public void BothKeySettingsAtOnceAreRefused() =>
        Assert.Throws<InvalidOperationException>(() => new PluginsOptions { SecretKey = PluginHarness.Key, SecretKeyFile = "/x" }.ReadSecretKey());
}
