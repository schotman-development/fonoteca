using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fonoteca.Plugins.Storage;

/// <summary>What an administrator set for each plugin. The plugins themselves are files, not rows.</summary>
internal sealed class PluginsDbContext(DbContextOptions<PluginsDbContext> options) : DbContext(options)
{
    public const string Schema = "plugins";

    public DbSet<SettingRow> Settings => Set<SettingRow>();
    public DbSet<EnabledRow> Enabled => Set<EnabledRow>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__migrations", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<SettingRow>(setting =>
        {
            setting.ToTable("settings");
            setting.HasKey(row => new { row.PluginId, row.Name });
        });
        modelBuilder.Entity<EnabledRow>(enabled =>
        {
            enabled.ToTable("enabled");
            enabled.HasKey(row => row.PluginId);
        });
    }
}

/// <summary>What <c>dotnet ef</c> builds the context with; it connects to nothing.</summary>
internal sealed class PluginsDbContextFactory : IDesignTimeDbContextFactory<PluginsDbContext>
{
    public PluginsDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<PluginsDbContext>)PluginsDbContext
            .Configure(new DbContextOptionsBuilder<PluginsDbContext>(), "Host=localhost")
            .Options);
}
