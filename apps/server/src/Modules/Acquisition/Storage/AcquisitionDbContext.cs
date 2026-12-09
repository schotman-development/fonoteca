using Fonoteca.Acquisition.Download;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fonoteca.Acquisition.Storage;

/// <summary>The list of downloads. The files are what counts; dropping this loses only the list.</summary>
internal sealed class AcquisitionDbContext(DbContextOptions<AcquisitionDbContext> options) : DbContext(options)
{
    public const string Schema = "acquisition";

    public DbSet<DownloadRow> Downloads => Set<DownloadRow>();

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
