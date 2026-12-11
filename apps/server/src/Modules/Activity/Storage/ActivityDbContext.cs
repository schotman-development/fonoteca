using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fonoteca.Activity.Storage;

internal sealed class ActivityDbContext(DbContextOptions<ActivityDbContext> options) : DbContext(options)
{
    public const string Schema = "activity";

    public DbSet<EventRow> Events => Set<EventRow>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__migrations", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<EventRow>(row =>
        {
            row.ToTable("events");
            row.HasKey(each => each.Id);
            row.Property(each => each.CountsJson).HasColumnType("jsonb");
            row.Property(each => each.FollowUpKind).HasConversion<string>();
            row.Property(each => each.ScopeKind).HasConversion<string>();
            row.HasIndex(each => each.AtUtc);
            row.HasIndex(each => new { each.ScopeKind, each.ScopeId, each.AtUtc });
            row.HasIndex(each => new { each.Source, each.AtUtc });
        });
    }
}

/// <summary>What <c>dotnet ef</c> builds the context with; it connects to nothing.</summary>
internal sealed class ActivityDbContextFactory : IDesignTimeDbContextFactory<ActivityDbContext>
{
    public ActivityDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<ActivityDbContext>)ActivityDbContext
            .Configure(new DbContextOptionsBuilder<ActivityDbContext>(), "Host=localhost")
            .Options);
}
