using System.Text.Encodings.Web;
using System.Text.Json;
using Fonoteca.Acquisition.Follow;
using Fonoteca.Acquisition.Wanted;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Mcp;

/// <summary>
/// Follow, Wanted and Upgrade for an agent: each tool is one call on the module interface the WebApi
/// calls too, so every rule (names, limits, what counts as an upgrade) stays the module's. An agent
/// is one caller with an account id of its own, so what it follows and wants is never a person's.
/// </summary>
internal static class FollowingTools
{
    /// <summary>The account every call is made as.</summary>
    public const string AgentAccountId = "agent";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static readonly IReadOnlyList<Tool> All =
    [
        new("list_follows", "The artists the agent follows.", [],
            async (call, services) => await services.GetRequiredService<IFollows>().GetAsync(AgentAccountId, call.Cancel).ConfigureAwait(false)),
        new("follow_artist", "Follow an artist by name: Added, AlreadyFollowed, BadName or TooMany.", ["name"],
            async (call, services) => (await services.GetRequiredService<IFollows>().AddAsync(AgentAccountId, call.Text("name"), call.Cancel).ConfigureAwait(false)).ToString()),
        new("unfollow_artist", "Stop following an artist; false where it was not followed.", ["name"],
            async (call, services) => await services.GetRequiredService<IFollows>().RemoveAsync(AgentAccountId, call.Text("name"), call.Cancel).ConfigureAwait(false)),
        new("list_wanted", "Albums missing, requested or upgradable, with what providers offer, dismissed albums and provider problems.", [],
            async (call, services) => await services.GetRequiredService<IWanted>().GetAsync(AgentAccountId, call.Cancel).ConfigureAwait(false)),
        new("list_upgrades", "Held albums a provider sells at a better quality.", [],
            async (call, services) => (await services.GetRequiredService<IWanted>().GetAsync(AgentAccountId, call.Cancel).ConfigureAwait(false))
                .Albums.Where(album => album.Reason == WantedReason.Upgrade).ToList()),
        new("refresh_wanted", "Ask the providers again about followed and wanted artists and held albums.", [],
            async (call, services) =>
            {
                await services.GetRequiredService<IWanted>().RefreshAsync(AgentAccountId, call.Cancel).ConfigureAwait(false);
                return "Refreshed";
            }),
        new("want_album", "Ask for an album by artist and title; year and releaseGroupId (a MusicBrainz id) are optional. Added, AlreadyWanted, TooMany or Invalid.", ["artist", "title"],
            async (call, services) => (await services.GetRequiredService<IWanted>()
                .WantAsync(AgentAccountId, new NewWant(call.Text("artist"), call.Text("title"), call.Number("year"), call.OptionalText("releaseGroupId")), call.Cancel).ConfigureAwait(false)).ToString()),
        new("unwant_album", "Take back a request for an album; false where it was not wanted.", ["artist", "title"],
            async (call, services) => await services.GetRequiredService<IWanted>().UnwantAsync(AgentAccountId, call.Text("artist"), call.Text("title"), call.Cancel).ConfigureAwait(false)),
        new("dismiss_album", "Hide an album from the wanted list; false where the names are unusable.", ["artist", "title"],
            async (call, services) => await services.GetRequiredService<IWanted>().DismissAsync(AgentAccountId, call.Text("artist"), call.Text("title"), call.Cancel).ConfigureAwait(false)),
        new("restore_album", "Show a dismissed album again; false where it was not dismissed.", ["artist", "title"],
            async (call, services) => await services.GetRequiredService<IWanted>().RestoreAsync(AgentAccountId, call.Text("artist"), call.Text("title"), call.Cancel).ConfigureAwait(false)),
        new("get_wanted_offer", "A provider's album with which tracks the library holds; heldAlbumId names the held album of an upgrade. Null where there is none.", ["providerId", "albumId"],
            async (call, services) => await services.GetRequiredService<IWanted>()
                .FindOfferAsync(call.Text("providerId"), call.Text("albumId"), call.OptionalText("heldAlbumId"), call.Cancel).ConfigureAwait(false)),
    ];

    public static string ToText(object? result) => JsonSerializer.Serialize(result, Json);
}

/// <summary>One tool: its name, what it does, the arguments it requires and the call it makes.</summary>
internal sealed record Tool(string Name, string Description, IReadOnlyList<string> Required, Func<ToolCall, IServiceProvider, Task<object?>> Run);

internal sealed record ToolCall(JsonElement Arguments, CancellationToken Cancel)
{
    /// <summary>Blank where absent, so the module's own rule refuses it.</summary>
    public string Text(string name) => OptionalText(name) ?? "";

    public string? OptionalText(string name) =>
        Arguments.ValueKind == JsonValueKind.Object && Arguments.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public int? Number(string name) =>
        Arguments.ValueKind == JsonValueKind.Object && Arguments.TryGetProperty(name, out var value) && value.TryGetInt32(out var number)
            ? number
            : null;
}
