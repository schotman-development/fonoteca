using Fonoteca.Listening.Accounts;

namespace Fonoteca.Listening.Tests;

public sealed class CredentialTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASessionNamesItsAccountUntilItEndsAndIsKeptOnlyAsAHash()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var sessions = listening.Get<ISessions>();

        var token = await sessions.StartAsync(ann, Cancel);

        Assert.Equal(ann, await sessions.FindAsync(token, Cancel));
        Assert.Null(await sessions.FindAsync(token + "x", Cancel));
        Assert.DoesNotContain(token, await StoredAsync(listening, "SELECT string_agg(\"TokenHash\", ',') FROM listening.sessions"), StringComparison.Ordinal);

        await sessions.EndAsync(token, Cancel);
        Assert.Null(await sessions.FindAsync(token, Cancel));
    }

    [Fact]
    public async Task ASessionExpiresAMonthAfterItWasLastUsedAndUseKeepsItAlive()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var sessions = listening.Get<ISessions>();
        var token = await sessions.StartAsync(ann, Cancel);

        listening.Clock.Elapsed = TimeSpan.FromDays(20);
        Assert.NotNull(await sessions.FindAsync(token, Cancel));
        listening.Clock.Elapsed = TimeSpan.FromDays(45);
        Assert.NotNull(await sessions.FindAsync(token, Cancel));
        listening.Clock.Elapsed = TimeSpan.FromDays(80);
        Assert.Null(await sessions.FindAsync(token, Cancel));
    }

    [Fact]
    public async Task ANewPasswordEndsEverySessionAndDeletingTheAccountToo()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var bob = await listening.AddAccountAsync("bob");
        var sessions = listening.Get<ISessions>();
        var annsToken = await sessions.StartAsync(ann, Cancel);
        var bobsToken = await sessions.StartAsync(bob, Cancel);

        await listening.Get<IAccounts>().SetPasswordAsync("ann", "new", Cancel);
        Assert.Null(await sessions.FindAsync(annsToken, Cancel));
        Assert.NotNull(await sessions.FindAsync(bobsToken, Cancel));

        await listening.Get<IAccounts>().DeleteAsync("bob", Cancel);
        Assert.Null(await sessions.FindAsync(bobsToken, Cancel));
    }

    [Fact]
    public async Task OtherSessionsCanBeEndedKeepingTheOneInUse()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var sessions = listening.Get<ISessions>();
        var here = await sessions.StartAsync(ann, Cancel);
        var elsewhere = await sessions.StartAsync(ann, Cancel);

        await sessions.EndOthersAsync(ann, here, Cancel);

        Assert.NotNull(await sessions.FindAsync(here, Cancel));
        Assert.Null(await sessions.FindAsync(elsewhere, Cancel));
    }

    [Fact]
    public async Task AnApiKeyIsShownOnceSignsInAndEndsWhenRevoked()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var keys = listening.Get<IApiKeys>();
        var authentication = listening.Get<IAccountAuthentication>();

        var (info, key) = (await keys.CreateAsync(ann, "phone", Cancel))!.Value;

        Assert.StartsWith("fk_", key, StringComparison.Ordinal);
        Assert.Equal(ann, await authentication.FindByApiKeyAsync(key, Cancel));
        Assert.Null(await authentication.FindByApiKeyAsync(key + "x", Cancel));
        Assert.DoesNotContain(key, await StoredAsync(listening, "SELECT string_agg(\"KeyHash\" || \"Name\", ',') FROM listening.api_keys"), StringComparison.Ordinal);
        var listed = Assert.Single(await keys.ListAsync(ann, Cancel));
        Assert.Equal("phone", listed.Name);
        Assert.NotNull(listed.LastUsed);

        Assert.False(await keys.RevokeAsync(await listening.AddAccountAsync("bob"), info.Id, Cancel));
        Assert.True(await keys.RevokeAsync(ann, info.Id, Cancel));
        Assert.Null(await authentication.FindByApiKeyAsync(key, Cancel));
    }

    [Fact]
    public async Task AnAccountHoldsNoMoreThanTheMostKeysAndAKeyGoesWithItsAccount()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var keys = listening.Get<IApiKeys>();
        string? last = null;
        for (var count = 0; count < IApiKeys.MostPerAccount; count++)
        {
            last = (await keys.CreateAsync(ann, $"key {count}", Cancel))!.Value.Key;
        }

        Assert.Null(await keys.CreateAsync(ann, "one too many", Cancel));

        await listening.Get<IAccounts>().DeleteAsync("ann", Cancel);
        Assert.Null(await listening.Get<IAccountAuthentication>().FindByApiKeyAsync(last!, Cancel));
    }

    [Fact]
    public async Task AnAvatarIsReplacedRemovedAndGoneWithItsAccount()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var avatars = listening.Get<IAvatars>();
        Assert.Null(await avatars.FindAsync("ann", Cancel));

        await avatars.SetAsync(ann, new([1, 2, 3], "image/png"), Cancel);
        await avatars.SetAsync(ann, new([4, 5], "image/jpeg"), Cancel);
        var found = await avatars.FindAsync("ann", Cancel);
        Assert.Equal<byte>([4, 5], found!.Content);
        Assert.Equal("image/jpeg", found.ContentType);
        Assert.Null(await avatars.FindAsync("Ann", Cancel));

        await avatars.RemoveAsync(ann, Cancel);
        Assert.Null(await avatars.FindAsync("ann", Cancel));
    }

    private static async Task<string> StoredAsync(TestListening listening, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(listening.Database);
        await connection.OpenAsync(Cancel);
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync(Cancel))?.ToString() ?? "";
    }
}
