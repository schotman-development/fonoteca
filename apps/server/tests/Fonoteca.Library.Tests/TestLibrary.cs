using System.Diagnostics;
using System.Globalization;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Facts;
using Fonoteca.Library.Scan;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Fonoteca.Library.Tests;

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

/// <summary>Music folders on disk, made with ffmpeg, and a library over them.</summary>
internal sealed class TestLibrary : IAsyncDisposable
{
    private readonly string _temporary = Directory.CreateTempSubdirectory("fonoteca-library-test-").FullName;
    private ServiceProvider? _services;

    public LibraryOptions Options { get; } = new();

    public List<(string From, string To)> Moves { get; } = [];

    public int ScansFinished { get; set; }

    /// <summary>What the library told the event log, in order.</summary>
    public List<NewEvent> Told { get; } = [];

    /// <summary>What the server's setting says; on, so that a test of a write need not turn it on.</summary>
    public bool FileWritesAllowed { get; set; } = true;

    public string Trash => Path.Combine(_temporary, "trash");

    public IServiceProvider Services => _services!;

    public string Root(int id) => Path.Combine(_temporary, "root" + id.ToString(CultureInfo.InvariantCulture));

    public static async Task<TestLibrary> CreateAsync(Postgres postgres, int roots = 1)
    {
        var library = new TestLibrary();
        library.Options.TrashPath = library.Trash;
        for (var id = 1; id <= roots; id++)
        {
            Directory.CreateDirectory(library.Root(id));
            library.Options.Roots.Add(new RootOptions { Id = id, Name = "Root " + id, Path = library.Root(id) });
        }

        library._services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IAlbumMoves>(new Recorder(library.Moves))
            .AddSingleton<IScanFinished>(new Counter(library))
            .AddSingleton<ISystemFacts>(new Facts(library))
            .AddSingleton<IEventLog>(new Log(library.Told))
            .AddLibrary(library.Options, postgres.NewDatabase())
            .BuildServiceProvider();
        await library.Services.MigrateLibraryAsync(TestContext.Current.CancellationToken);
        return library;
    }

    public T Get<T>()
        where T : notnull => Services.GetRequiredService<T>();

    public Task ScanAsync() => ((LibraryScanner)Get<ILibraryScan>()).RunAsync();

    /// <summary>A second of a tone, its pitch telling the audio apart from other files'.</summary>
    public string Add(int root, string path, int pitch, params string[] tags)
    {
        var file = Path.Combine(Root(root), path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var arguments = new List<string>
        {
            "-v", "error", "-y", "-f", "lavfi", "-i", $"sine=frequency={pitch}:duration=1",
        };
        foreach (var tag in tags)
        {
            arguments.AddRange(["-metadata", tag]);
        }

        arguments.Add(file);
        Ffmpeg(arguments);
        return file;
    }

    public void AddImage(int root, string path)
    {
        var file = Path.Combine(Root(root), path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Ffmpeg(["-v", "error", "-y", "-f", "lavfi", "-i", "color=red:size=64x32", "-frames:v", "1", file]);
    }

    public static void Retag(string file, params string[] tags)
    {
        var temporary = file + ".retag" + Path.GetExtension(file);
        var arguments = new List<string> { "-v", "error", "-y", "-i", file, "-map", "0", "-c", "copy" };
        foreach (var tag in tags)
        {
            arguments.AddRange(["-metadata", tag]);
        }

        arguments.Add(temporary);
        Ffmpeg(arguments);
        File.Move(temporary, file, overwrite: true);
    }

    public async ValueTask DisposeAsync()
    {
        await _services!.DisposeAsync();

        // Each test has a database of its own and PostgreSQL a limit on clients: a pool outlives its context.
        Npgsql.NpgsqlConnection.ClearAllPools();
        Directory.Delete(_temporary, recursive: true);
    }

    private static void Ffmpeg(IEnumerable<string> arguments)
    {
        using var process = Process.Start("ffmpeg", arguments);
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private sealed class Facts(TestLibrary library) : ISystemFacts
    {
        public Task<SystemFacts> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new SystemFacts(library.FileWritesAllowed, []));
    }

    private sealed class Counter(TestLibrary library) : IScanFinished
    {
        public Task ScanFinishedAsync(CancellationToken cancellationToken)
        {
            library.ScansFinished++;
            return Task.CompletedTask;
        }
    }

    private sealed class Recorder(List<(string, string)> moves) : IAlbumMoves
    {
        public Task AlbumMovedAsync(string oldId, string newId, CancellationToken cancellationToken)
        {
            moves.Add((oldId, newId));
            return Task.CompletedTask;
        }
    }
}

internal sealed class Log(List<NewEvent> told) : IEventLog
{
    public Task AppendAsync(NewEvent newEvent, CancellationToken cancellationToken)
    {
        told.Add(newEvent);
        return Task.CompletedTask;
    }
}
