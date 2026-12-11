using Fonoteca.Acquisition.Download;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fonoteca.Acquisition.Storage;

/// <summary>The list of downloads, which the files outrank, and what accounts follow, want and dismiss, and what providers offered as held albums.</summary>
internal sealed class AcquisitionDbContext(DbContextOptions<AcquisitionDbContext> options) : DbContext(options)
{
    public const string Schema = "acquisition";

    public DbSet<DownloadRow> Downloads => Set<DownloadRow>();
    public DbSet<FollowRow> Follows => Set<FollowRow>();
    public DbSet<SearchRow> Searches => Set<SearchRow>();
    public DbSet<DismissedRow> Dismissed => Set<DismissedRow>();
    public DbSet<WantRow> Wants => Set<WantRow>();
    public DbSet<UpgradeMatchRow> UpgradeMatches => Set<UpgradeMatchRow>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__migrations", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<DownloadRow>(download =>
        {
            download.ToTable("downloads");
            download.HasKey(row => row.Id);
            download.Property(row => row.State).HasConversion<string>();
            download.HasIndex(row => row.State);
            download.HasIndex(row => new { row.ProviderId, row.AlbumId }).IsUnique().HasFilter(DownloadStore.ActiveFilter);
        });
        modelBuilder.Entity<FollowRow>(follow =>
        {
            follow.ToTable("follows");
            follow.HasKey(row => new { row.AccountId, row.Key });
        });
        modelBuilder.Entity<SearchRow>(search =>
        {
            search.ToTable("searches");
            search.HasKey(row => new { row.ArtistKey, row.ProviderId });
        });
        modelBuilder.Entity<DismissedRow>(dismissed =>
        {
            dismissed.ToTable("dismissed");
            dismissed.HasKey(row => new { row.AccountId, row.ArtistKey, row.TitleKey });
        });
        modelBuilder.Entity<WantRow>(want =>
        {
            want.ToTable("wants");
            want.HasKey(row => new { row.AccountId, row.ArtistKey, row.TitleKey });
        });
        modelBuilder.Entity<UpgradeMatchRow>(match =>
        {
            match.ToTable("upgrade_matches");
            match.HasKey(row => new { row.AlbumId, row.ProviderId });
        });
    }
}

/// <summary>What <c>dotnet ef</c> builds the context with; it connects to nothing.</summary>
internal sealed class AcquisitionDbContextFactory : IDesignTimeDbContextFactory<AcquisitionDbContext>
{
    public AcquisitionDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<AcquisitionDbContext>)AcquisitionDbContext
            .Configure(new DbContextOptionsBuilder<AcquisitionDbContext>(), "Host=localhost")
            .Options);
}
