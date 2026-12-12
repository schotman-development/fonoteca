using System.Text.Json;
using Fonoteca.Library.Attribution;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Writing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fonoteca.Library.Index;

/// <summary>
/// The index of what the files say. Dropping it loses nothing a scan cannot read again, except the
/// decisions: those are a person's answers.
/// </summary>
internal sealed class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public const string Schema = "library";

    public DbSet<SongRow> Songs => Set<SongRow>();
    public DbSet<AlbumRow> Albums => Set<AlbumRow>();
    public DbSet<FolderRow> Folders => Set<FolderRow>();
    public DbSet<ArtistRow> Artists => Set<ArtistRow>();
    public DbSet<StateRow> State => Set<StateRow>();
    public DbSet<DecisionRow> Decisions => Set<DecisionRow>();
    public DbSet<AnalysisRow> Analysis => Set<AnalysisRow>();
    public DbSet<IdentificationRow> Identification => Set<IdentificationRow>();
    public DbSet<IntegrityRow> Integrity => Set<IntegrityRow>();
    public DbSet<JournalRow> Journal => Set<JournalRow>();
    public DbSet<AttributionRow> Attribution => Set<AttributionRow>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__migrations", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<SongRow>(song =>
        {
            song.HasKey(row => row.Key);
            song.HasIndex(row => row.SongId);
            song.HasIndex(row => row.AlbumId);
            song.HasIndex(row => row.FolderId);
            song.Property(row => row.RecordingId)
                .HasComputedColumnSql("\"Song\" ->> 'MusicBrainzId'", stored: true);
            song.HasIndex(row => row.RecordingId);
            song.Property(row => row.Codec).HasComputedColumnSql("lower(\"Facts\" ->> 'Codec')", stored: true);
            song.Property(row => row.BitDepth).HasComputedColumnSql("(\"Facts\" ->> 'BitDepth')::integer", stored: true);
            song.Property(row => row.SamplingRate).HasComputedColumnSql("(\"Facts\" ->> 'SamplingRate')::integer", stored: true);
            song.Property(row => row.BitRateKbps).HasComputedColumnSql("(\"Facts\" ->> 'BitRateKbps')::integer", stored: true);
            AsJson(song, row => row.Song);
            AsJson(song, row => row.Facts);
        });
        modelBuilder.Entity<AlbumRow>(album =>
        {
            album.Property(row => row.MusicBrainzId).HasComputedColumnSql("\"Summary\" ->> 'MusicBrainzId'", stored: true);
            album.Property(row => row.HasLabel)
                .HasComputedColumnSql("coalesce(jsonb_array_length(\"Summary\" -> 'RecordLabels'), 0) > 0", stored: true);
            AsJson(album, row => row.Summary);
        });
        modelBuilder.Entity<FolderRow>(folder =>
        {
            folder.HasIndex(row => row.ParentId);
            folder.Ignore(row => row.HasCover);
        });
        modelBuilder.Entity<ArtistRow>(artist =>
        {
            artist.Property(row => row.MusicBrainzId)
                .HasComputedColumnSql("lower(\"Summary\" ->> 'MusicBrainzId')", stored: true);
            artist.HasIndex(row => row.MusicBrainzId);
            AsJson(artist, row => row.Summary);
            AsJson(artist, row => row.Parts);
        });
        modelBuilder.Entity<DecisionRow>().HasKey(row => new { row.Kind, row.Subject });
        modelBuilder.Entity<AnalysisRow>().HasKey(row => row.SongKey);
        modelBuilder.Entity<IntegrityRow>().HasKey(row => row.SongKey);
        modelBuilder.Entity<IdentificationRow>(row =>
        {
            row.HasKey(each => each.SongKey);
            row.Property(each => each.Outcome).HasConversion<string>();
        });
        modelBuilder.Entity<AttributionRow>(attribution =>
        {
            attribution.HasKey(row => row.FolderId);
            attribution.Property(row => row.Order).HasConversion<string>();
            AsJson(attribution, row => row.Files);
        });
        modelBuilder.Entity<JournalRow>(entry =>
        {
            entry.Property(row => row.Kind).HasConversion<string>();
            entry.HasIndex(row => row.SongIds).HasMethod("gin");
            entry.HasIndex(row => row.FolderId);
            AsJson(entry, row => row.Detail);
        });
        modelBuilder.Entity<StateRow>().Property(row => row.Id).ValueGeneratedNever();
    }

    private static void AsJson<TRow, TValue>(
        EntityTypeBuilder<TRow> row,
        System.Linq.Expressions.Expression<Func<TRow, TValue>> property)
        where TRow : class =>
        row.Property(property)
            .HasColumnType("jsonb")
            .HasConversion(
                value => JsonSerializer.Serialize(value, JsonSerializerOptions.Default),
                stored => JsonSerializer.Deserialize<TValue>(stored, JsonSerializerOptions.Default)!);
}

/// <summary>What <c>dotnet ef</c> builds the context with; it connects to nothing.</summary>
internal sealed class LibraryDbContextFactory : IDesignTimeDbContextFactory<LibraryDbContext>
{
    public LibraryDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<LibraryDbContext>)LibraryDbContext
            .Configure(new DbContextOptionsBuilder<LibraryDbContext>(), "Host=localhost")
            .Options);
}
