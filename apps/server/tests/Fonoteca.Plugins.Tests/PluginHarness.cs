using Fonoteca.Plugins.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Plugins.Tests;

/// <summary>The module over a database of its own and a plugins folder holding the sample, an empty folder and a broken one.</summary>
internal sealed class PluginHarness : IAsyncDisposable
{
    public static readonly string Key = Convert.ToBase64String(new byte[32]);

    private readonly string folder = Path.Combine(Path.GetTempPath(), "plugins-" + Guid.NewGuid().ToString("N"));
    private readonly string connection;
    private ServiceProvider services = null!;

    private PluginHarness(string connection) => this.connection = connection;

    public PluginCatalog Catalog { get; private set; } = null!;
    public IPlugins Plugins => services.GetRequiredService<IPlugins>();

    public static async Task<PluginHarness> CreateAsync(Postgres postgres, bool withKey = true)
    {
        var harness = new PluginHarness(postgres.NewDatabase());
        harness.Lay();
        await harness.StartAsync(withKey ? Key : null, migrate: true);
        return harness;
    }

    /// <summary>Starts the module again over what is kept, as the host does after a restart.</summary>
    public async Task RestartAsync(string? secretKey = null)
    {
        await services.DisposeAsync();
        await StartAsync(secretKey ?? Key, migrate: false);
    }

    public async Task<IReadOnlyList<SettingRow>> RowsAsync()
    {
        var database = services.GetRequiredService<IDbContextFactory<PluginsDbContext>>();
        using var context = await database.CreateDbContextAsync(TestContext.Current.CancellationToken);
        return await context.Settings.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await services.DisposeAsync();
        Directory.Delete(folder, recursive: true);
    }

    private async Task StartAsync(string? secretKey, bool migrate)
    {
        var options = new PluginsOptions { Path = folder, SecretKey = secretKey };
        Catalog = PluginCatalog.Load(folder);
        services = new ServiceCollection().AddPlugins(options, connection, Catalog).BuildServiceProvider();
        if (migrate)
        {
            await services.MigratePluginsAsync(TestContext.Current.CancellationToken);
        }

        await services.GetRequiredService<IPluginRuntime>().StartAsync(TestContext.Current.CancellationToken);
    }

    private void Lay()
    {
        Directory.CreateDirectory(Path.Combine(folder, "SamplePlugin"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "SamplePlugin.dll"), Path.Combine(folder, "SamplePlugin", "SamplePlugin.dll"));
        Directory.CreateDirectory(Path.Combine(folder, "Empty"));
        Directory.CreateDirectory(Path.Combine(folder, "Bad"));
        File.WriteAllText(Path.Combine(folder, "Bad", "Bad.dll"), "this is not an assembly");
    }
}
