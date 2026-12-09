using System.Text.Json;
using Fonoteca.Library.Browsing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fonoteca.Library.Index;

/// <summary>The index of what the files say. Dropping it loses nothing a scan cannot read again.</summary>
internal sealed class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public const string Schema = "library";

    public DbSet<SongRow> Songs => Set<SongRow>();
    public DbSet<AlbumRow> Albums => Set<AlbumRow>();
    public DbSet<FolderRow> Folders => Set<FolderRow>();
    public DbSet<ArtistRow> Artists => Set<ArtistRow>();
    public DbSet<StateRow> State => Set<StateRow>();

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
            AsJson(song, row => row.Song);
            AsJson(song, row => row.Facts);
        });
        modelBuilder.Entity<AlbumRow>(album => AsJson(album, row => row.Summary));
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
