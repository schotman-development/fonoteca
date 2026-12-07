using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fonoteca.Listening.Storage;

/// <summary>What listeners did and own. Unlike the library's index, nothing can rebuild it.</summary>
internal sealed class ListeningDbContext(DbContextOptions<ListeningDbContext> options) : DbContext(options)
{
    public const string Schema = "listening";

    public DbSet<AccountRow> Accounts => Set<AccountRow>();
    public DbSet<HeartRow> Hearts => Set<HeartRow>();
    public DbSet<RatingRow> Ratings => Set<RatingRow>();
    public DbSet<PlayRow> Plays => Set<PlayRow>();
    public DbSet<ListenBrainzLinkRow> ListenBrainzLinks => Set<ListenBrainzLinkRow>();
    public DbSet<PlaylistRow> Playlists => Set<PlaylistRow>();
    public DbSet<PlayQueueRow> PlayQueues => Set<PlayQueueRow>();
    public DbSet<SessionRow> Sessions => Set<SessionRow>();
    public DbSet<ApiKeyRow> ApiKeys => Set<ApiKeyRow>();
    public DbSet<AvatarRow> Avatars => Set<AvatarRow>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__migrations", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<AccountRow>(account =>
        {
            account.ToTable("accounts");
            account.HasIndex(row => row.FoldedName).IsUnique();
        });
        modelBuilder.Entity<HeartRow>(heart =>
        {
            heart.ToTable("hearts");
            heart.HasKey(row => new { row.AccountId, row.ItemId });
            heart.HasIndex(row => row.ItemId);
            OwnedBy(heart);
        });
        modelBuilder.Entity<RatingRow>(rating =>
        {
            rating.ToTable("ratings");
            rating.HasKey(row => new { row.AccountId, row.ItemId });
            rating.HasIndex(row => row.ItemId);
            OwnedBy(rating);
        });
        modelBuilder.Entity<PlayRow>(play =>
        {
            play.ToTable("plays");
            play.HasIndex(row => new { row.AccountId, row.SongId });
            play.HasIndex(row => new { row.AccountId, row.AlbumId });
            play.HasIndex(row => row.AlbumId);
            OwnedBy(play);
        });
        modelBuilder.Entity<ListenBrainzLinkRow>(link =>
        {
            link.ToTable("listenbrainz_links");
            link.HasKey(row => row.AccountId);
            OwnedBy(link);
        });
        modelBuilder.Entity<PlaylistRow>(playlist =>
        {
            playlist.ToTable("playlists");
            playlist.HasOne(row => row.Owner).WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<SessionRow>(session =>
        {
            session.ToTable("sessions");
            session.HasKey(row => row.TokenHash);
            session.HasIndex(row => row.AccountId);
            OwnedBy(session);
        });
        modelBuilder.Entity<ApiKeyRow>(key =>
        {
            key.ToTable("api_keys");
            key.HasKey(row => row.Id);
            key.HasIndex(row => row.KeyHash).IsUnique();
            key.HasIndex(row => row.AccountId);
            OwnedBy(key);
        });
        modelBuilder.Entity<AvatarRow>(avatar =>
        {
            avatar.ToTable("avatars");
            avatar.HasKey(row => row.AccountId);
            OwnedBy(avatar);
        });
        modelBuilder.Entity<PlayQueueRow>(queue =>
        {
            queue.ToTable("play_queues");
            queue.HasKey(row => row.AccountId);
            OwnedBy(queue);
        });
    }

    // Deleting an account takes everything that is its own with it.
    private static void OwnedBy<TRow>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TRow> row)
        where TRow : class, IOwnedRow =>
        row.HasOne<AccountRow>().WithMany().HasForeignKey(owned => owned.AccountId).OnDelete(DeleteBehavior.Cascade);
}

/// <summary>What <c>dotnet ef</c> builds the context with; it connects to nothing.</summary>
internal sealed class ListeningDbContextFactory : IDesignTimeDbContextFactory<ListeningDbContext>
{
    public ListeningDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<ListeningDbContext>)ListeningDbContext
            .Configure(new DbContextOptionsBuilder<ListeningDbContext>(), "Host=localhost")
            .Options);
}
