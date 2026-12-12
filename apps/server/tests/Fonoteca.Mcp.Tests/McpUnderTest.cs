using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Wanted;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Mcp.Tests;

internal sealed class McpUnderTest : IAsyncDisposable
{
    public const string Token = "secret";

    private readonly WebApplication _app;

    private McpUnderTest(WebApplication app, HttpClient client, RecordingFollowing following)
    {
        _app = app;
        Client = client;
        Following = following;
    }

    public HttpClient Client { get; }

    public RecordingFollowing Following { get; }

    public static async Task<McpUnderTest> StartAsync(string? token = Token)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Mcp:Token"] = token });
        var following = new RecordingFollowing();
        builder.Services.AddSingleton<IFollows>(following);
        builder.Services.AddSingleton<IWanted>(following);
        var app = builder.Build();
        app.MapMcp();
        await app.StartAsync().ConfigureAwait(false);
        var client = app.GetTestClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return new McpUnderTest(app, client, following);
    }

    public async Task<JsonElement> RpcAsync(string method, object? parameters = null)
    {
        var response = await Client.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method, @params = parameters }).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
    }

    /// <summary>The text a tool answered, or the error's message.</summary>
    public async Task<string> CallAsync(string tool, object? arguments = null)
    {
        var answer = await RpcAsync("tools/call", new { name = tool, arguments }).ConfigureAwait(false);
        return answer.TryGetProperty("error", out var error)
            ? "error: " + error.GetProperty("message").GetString()
            : answer.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>Remembers who each call was made as, and holds one upgrade and one missing album.</summary>
internal sealed class RecordingFollowing : IFollows, IWanted
{
    public List<(string Account, string Name)> Followed { get; } = [];

    public List<(string Account, NewWant Want)> Wants { get; } = [];

    public List<string> Refreshed { get; } = [];

    public Task<IReadOnlyList<Follow>> GetAsync(string accountId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Follow>>([.. Followed.Where(follow => follow.Account == accountId).Select(follow => new Follow(follow.Name, DateTimeOffset.UnixEpoch))]);

    public Task<FollowOutcome> AddAsync(string accountId, string name, CancellationToken cancellationToken)
    {
        if (name == "")
        {
            return Task.FromResult(FollowOutcome.BadName);
        }

        Followed.Add((accountId, name));
        return Task.FromResult(FollowOutcome.Added);
    }

    public Task<bool> RemoveAsync(string accountId, string name, CancellationToken cancellationToken) =>
        Task.FromResult(Followed.Remove((accountId, name)));

    Task<WantedList> IWanted.GetAsync(string accountId, CancellationToken cancellationToken) =>
        Task.FromResult(new WantedList(
            [
                new WantedAlbum("Artist", "Missing", 2000, []),
                new WantedAlbum("Artist", "Held", 1999, [], WantedReason.Upgrade, Upgrade: new WantedUpgrade("held-1", "FLAC 16/44.1", "FLAC 24/96")),
            ],
            [],
            [],
            null));

    public Task RefreshAsync(string accountId, CancellationToken cancellationToken)
    {
        Refreshed.Add(accountId);
        return Task.CompletedTask;
    }

    public Task<WantOutcome> WantAsync(string accountId, NewWant want, CancellationToken cancellationToken)
    {
        Wants.Add((accountId, want));
        return Task.FromResult(want.Artist == "" ? WantOutcome.Invalid : WantOutcome.Added);
    }

    public Task<bool> UnwantAsync(string accountId, string artist, string title, CancellationToken cancellationToken) =>
        Task.FromResult(Wants.RemoveAll(want => want.Account == accountId && want.Want.Artist == artist && want.Want.Title == title) > 0);

    public Task<bool> DismissAsync(string accountId, string artist, string title, CancellationToken cancellationToken) => Task.FromResult(artist != "");

    public Task<bool> RestoreAsync(string accountId, string artist, string title, CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<WantedOfferDetail?> FindOfferAsync(string providerId, string albumId, string? heldAlbumId, CancellationToken cancellationToken) =>
        Task.FromResult<WantedOfferDetail?>(null);
}
