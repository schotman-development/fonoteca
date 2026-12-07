using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Albums;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.ListenBrainz;
using Fonoteca.Listening.Playlists;
using Fonoteca.Listening.PlayQueues;
using Fonoteca.Listening.Plays;
using Fonoteca.Listening.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fonoteca.Listening;

/// <summary>What the host calls to keep what listeners do.</summary>
public static class ListeningModule
{
    public static IServiceCollection AddListening(
        this IServiceCollection services,
        ListeningOptions options,
        string connectionString)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContextFactory<ListeningDbContext>(
            builder => ListeningDbContext.Configure(builder, connectionString));
        services.AddSingleton(new PasswordVault(options.ReadPasswordKey()));
        services.TryAddSingleton(_ => new ListenBrainzClient(new SocketsHttpHandler(), new Uri(options.ListenBrainzUrl)));
        services.AddSingleton<ListenBrainzSignal>();
        services.AddSingleton<IListenBrainzRelay, ListenBrainzRelay>();
        services.AddSingleton<IListenBrainzLinks, ListenBrainzLinkStore>();
        services.AddSingleton<IListenBrainzImport, ListenBrainzImporter>();
        services.AddSingleton<PlayingBoard>();
        services.AddSingleton<SignInLimiter>();
        services.AddSingleton<AccountStore>();
        services.AddSingleton<IAccountAuthentication>(services => services.GetRequiredService<AccountStore>());
        services.AddSingleton<IAccounts>(services => services.GetRequiredService<AccountStore>());
        services.AddSingleton<IAvatars, AvatarStore>();
        services.AddSingleton<ISessions, SessionStore>();
        services.AddSingleton<IApiKeys, ApiKeyStore>();
        services.AddSingleton<IHearts, HeartStore>();
        services.AddSingleton<IRatings, RatingStore>();
        services.AddSingleton<IPlayHistory, PlayStore>();
        services.AddSingleton<IPlaylists, PlaylistStore>();
        services.AddSingleton<IPlayQueues, PlayQueueStore>();
        services.AddSingleton<IAlbumRenames, AlbumRenames>();
        return services;
    }

    /// <summary>
    /// Brings the tables up to this version, before anything asks of them, and refuses a key that does not
    /// open the stored passwords.
    /// </summary>
    public static async Task MigrateListeningAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<IDbContextFactory<ListeningDbContext>>();
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<AccountStore>().RequireKeyAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes the first admin where there is no account yet, and returns its password, which is
    /// stored nowhere else. Null where there was an account.
    /// </summary>
    public static async Task<string?> CreateFirstAdminAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var accounts = services.GetRequiredService<IAccounts>();
        if ((await accounts.GetAllAsync(cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return null;
        }

        var password = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        var everyRole = Enum.GetValues<AccountRoles>().Aggregate((roles, role) => roles | role);
        var change = await accounts
            .AddAsync(new Account("admin") { Roles = everyRole }, password, cancellationToken)
            .ConfigureAwait(false);

        // Another server starting at the same moment made it first.
        return change == AccountChange.Done ? password : null;
    }
}
