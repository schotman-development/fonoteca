using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fonoteca.Insights.Storage;

/// <summary>What other services said. Dropping it loses nothing they cannot say again.</summary>
internal sealed class InsightsDbContext(DbContextOptions<InsightsDbContext> options) : DbContext(options)
{
    public const string Schema = "insights";

    public DbSet<ArtistFactsRow> Artists => Set<ArtistFactsRow>();
    public DbSet<AlbumFactsRow> Albums => Set<AlbumFactsRow>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__migrations", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<ArtistFactsRow>(artist =>
        {
            artist.ToTable("artists");
            artist.HasKey(row => row.ArtistId);
        });
        modelBuilder.Entity<AlbumFactsRow>(album =>
        {
            album.ToTable("albums");
            album.HasKey(row => row.AlbumId);
        });
    }
}

/// <summary>What <c>dotnet ef</c> builds the context with; it connects to nothing.</summary>
internal sealed class InsightsDbContextFactory : IDesignTimeDbContextFactory<InsightsDbContext>
{
    public InsightsDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<InsightsDbContext>)InsightsDbContext
            .Configure(new DbContextOptionsBuilder<InsightsDbContext>(), "Host=localhost")
            .Options);
}
