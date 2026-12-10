using Fonoteca.Sdk.Downloads;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Fonoteca.Acquisition.Tests.Postgres))]

namespace Fonoteca.Acquisition.Tests;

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
