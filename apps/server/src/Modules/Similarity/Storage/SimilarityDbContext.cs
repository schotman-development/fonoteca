using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fonoteca.Similarity.Storage;

/// <summary>What the model heard. Dropping it loses nothing a new listening cannot make again.</summary>
internal sealed class SimilarityDbContext(DbContextOptions<SimilarityDbContext> options) : DbContext(options)
{
    public const string Schema = "similarity";

    public DbSet<VectorRow> Vectors => Set<VectorRow>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__migrations", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<VectorRow>(vector =>
        {
            vector.ToTable("vectors");
            vector.HasKey(row => row.SongId);
            vector.HasIndex(row => row.Model);
        });
    }
}

/// <summary>What <c>dotnet ef</c> builds the context with; it connects to nothing.</summary>
internal sealed class SimilarityDbContextFactory : IDesignTimeDbContextFactory<SimilarityDbContext>
{
    public SimilarityDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<SimilarityDbContext>)SimilarityDbContext
            .Configure(new DbContextOptionsBuilder<SimilarityDbContext>(), "Host=localhost")
            .Options);
}
