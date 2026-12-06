using Fonoteca.Listening.Accounts;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Fonoteca.Listening.Tests.Postgres))]

namespace Fonoteca.Listening.Tests;

/// <summary>A PostgreSQL for the whole run; each test takes a database of its own in it.</summary>
public sealed class Postgres : IAsyncLifetime
{
    // A static constructor runs before the builder below asks for a container runtime.
    static Postgres()
    {
        var socket = Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "", "podman/podman.sock");
        if (Environment.GetEnvironmentVariable("DOCKER_HOST") is null && File.Exists(socket))
        {
            Environment.SetEnvironmentVariable("DOCKER_HOST", $"unix://{socket}");
            Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
        }
    }

    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder("docker.io/library/postgres:18-alpine").Build();

    public string NewDatabase() =>
        new Npgsql.NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = "test_" + Guid.NewGuid().ToString("N"),
        }.ConnectionString;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}

/// <summary>A clock a test moves on by hand.</summary>
internal sealed class TestClock : TimeProvider
{
    public static readonly DateTimeOffset Now = new(2026, 3, 4, 12, 0, 0, TimeSpan.Zero);

    public TimeSpan Elapsed { get; set; }

    public override DateTimeOffset GetUtcNow() => Now + Elapsed;
}

/// <summary>The module over a database of its own.</summary>
internal sealed class TestListening : IAsyncDisposable
{
    public static readonly string Key = Convert.ToBase64String(new byte[32]);

    private ServiceProvider? _services;

    public TestClock Clock { get; } = new();

    public IServiceProvider Services => _services!;

    /// <summary>The connection string of this test's database.</summary>
    public string Database { get; private set; } = "";

    public static async Task<TestListening> CreateAsync(
        Postgres postgres,
        string? key = null,
        string? database = null,
        Action<IServiceCollection>? configure = null)
    {
        var listening = new TestListening { Database = database ?? postgres.NewDatabase() };
        var services = new ServiceCollection().AddLogging().AddSingleton<TimeProvider>(listening.Clock);
        configure?.Invoke(services);
        listening._services = services
            .AddListening(new ListeningOptions { PasswordKey = key ?? Key }, listening.Database)
            .BuildServiceProvider();
        await listening.Services.MigrateListeningAsync(TestContext.Current.CancellationToken);
        return listening;
    }

    public T Get<T>()
        where T : notnull => Services.GetRequiredService<T>();

    /// <summary>Adds an account that may do nothing but listen, and returns it as stored.</summary>
    public async Task<Account> AddAccountAsync(string username, AccountRoles roles = AccountRoles.Stream)
    {
        var accounts = Get<IAccounts>();
        var change = await accounts.AddAsync(
            new Account(username) { Roles = roles },
            "secret",
            TestContext.Current.CancellationToken);
        Assert.Equal(AccountChange.Done, change);
        return (await accounts.FindAsync(username, TestContext.Current.CancellationToken))!;
    }

    public async ValueTask DisposeAsync() => await _services!.DisposeAsync();
}
