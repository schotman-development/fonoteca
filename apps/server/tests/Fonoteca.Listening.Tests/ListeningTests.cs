using Fonoteca.Listening.Accounts;
using Fonoteca.Listening.Albums;
using Fonoteca.Listening.Hearts;
using Fonoteca.Listening.Playlists;
using Fonoteca.Listening.PlayQueues;
using Fonoteca.Listening.Plays;

namespace Fonoteca.Listening.Tests;

public sealed class ListeningTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AccountsSignInByPasswordAndByToken()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("Ann", AccountRoles.Admin | AccountRoles.Stream);
        var authentication = listening.Get<IAccountAuthentication>();

        Assert.Equal(ann, await authentication.VerifyPasswordAsync("Ann", "secret", Cancel));
        Assert.Null(await authentication.VerifyPasswordAsync("Ann", "Secret", Cancel));
        Assert.Null(await authentication.VerifyPasswordAsync("ann", "secret", Cancel));
        Assert.Null(await authentication.VerifyPasswordAsync("Bob", "secret", Cancel));

        // The Subsonic token scheme is md5("secret" + "salt"), so the test has to compute one.
#pragma warning disable CA5351
        var token = Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData("secretsalt"u8));
#pragma warning restore CA5351
        Assert.Equal(ann, await authentication.VerifyTokenAsync("Ann", token, "salt", Cancel));
        Assert.Null(await authentication.VerifyTokenAsync("Ann", token, "pepper", Cancel));
        Assert.Null(await authentication.FindByApiKeyAsync("anything", Cancel));
        Assert.Null(await authentication.FindByApiKeyAsync("fk_anything", Cancel));
    }

    [Fact]
    public async Task APasswordIsStoredSealedAndAWrongKeyRefusesToStart()
    {
        await using var first = await TestListening.CreateAsync(postgres);
        await first.AddAccountAsync("ann");
        await using var connection = new Npgsql.NpgsqlConnection(first.Database);
        await connection.OpenAsync(Cancel);
        await using var command = new Npgsql.NpgsqlCommand("SELECT \"Password\" FROM listening.accounts", connection);
        var stored = (byte[])(await command.ExecuteScalarAsync(Cancel))!;
        Assert.DoesNotContain("secret", System.Text.Encoding.Latin1.GetString(stored), StringComparison.Ordinal);

        var otherKey = Convert.ToBase64String(Enumerable.Repeat((byte)1, 32).ToArray());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => TestListening.CreateAsync(postgres, otherKey, first.Database));
    }

    [Fact]
    public void ABase64KeyWithASpaceInsideIsRefused()
    {
        var key = TestListening.Key.Insert(20, " ");
        Assert.Throws<InvalidOperationException>(() => new ListeningOptions { PasswordKey = key }.ReadPasswordKey());
    }

    [Fact]
    public async Task ChangesToOnePlaylistAtOnceAreAllKept()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        await listening.AddAccountAsync("ann");
        var playlists = listening.Get<IPlaylists>();
        var made = await playlists.AddAsync("ann", "Mix", [], Cancel);

        await Task.WhenAll(Enumerable.Range(0, 30).Select(song => playlists.ChangeAsync(
            made.Id,
            async current =>
            {
                await Task.Yield();
                return current with { SongIds = [.. current.SongIds, "s" + song] };
            },
            Cancel)));

        Assert.Equal(30, (await playlists.FindAsync(made.Id, Cancel))!.SongIds.Count);
        Assert.Null(await playlists.ChangeAsync("pl-nothing", current => Task.FromResult(current), Cancel));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("AAAA", null)]
    public void TheKeyIsOneOfThirtyTwoBytes(string? key, string? file)
    {
        var options = new ListeningOptions { PasswordKey = key, PasswordKeyFile = file };
        Assert.Throws<InvalidOperationException>(() => options.ReadPasswordKey());
    }

    [Fact]
    public void TheKeyCanComeFromAFile()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, TestListening.Key + "\n");
            Assert.Equal(32, new ListeningOptions { PasswordKeyFile = file }.ReadPasswordKey().Length);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task NoTwoNamesDifferOnlyInCaseAndTheLastAdminStays()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var accounts = listening.Get<IAccounts>();
        var ann = await listening.AddAccountAsync("Ann", AccountRoles.Admin);
        await listening.AddAccountAsync("bob");

        Assert.Equal(AccountChange.NameTaken, await accounts.AddAsync(new Account("ANN"), "x", Cancel));
        Assert.Equal(AccountChange.LastAdmin, await accounts.SaveAsync(ann with { Roles = AccountRoles.Stream }, Cancel));
        Assert.Equal(AccountChange.LastAdmin, await accounts.DeleteAsync("Ann", Cancel));
        Assert.Equal(AccountChange.NotFound, await accounts.DeleteAsync("ann", Cancel));

        await listening.AddAccountAsync("Cy", AccountRoles.Admin);
        Assert.Equal(AccountChange.Done, await accounts.SaveAsync(ann with { Roles = AccountRoles.Stream, Email = "a@b" }, Cancel));
        Assert.Equal(["Ann", "bob", "Cy"], (await accounts.GetAllAsync(Cancel)).Select(account => account.Username));
        Assert.Equal("a@b", (await accounts.FindAsync("Ann", Cancel))!.Email);
    }

    [Fact]
    public async Task ChangesToDifferentFieldsOfOneAccountMadeAtOnceAreAllKept()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var accounts = listening.Get<IAccounts>();
        await listening.AddAccountAsync("ann", AccountRoles.Admin);

        var changes = Enumerable.Range(0, 4).Select(number => number % 2 == 0
            ? accounts.ChangeAsync("ann", account => account with { Email = "a@b" }, Cancel)
            : accounts.ChangeAsync("ann", account => account with { MaximumBitRateKbps = 128 }, Cancel));
        Assert.All(await Task.WhenAll(changes), change => Assert.Equal(AccountChange.Done, change));

        var saved = (await accounts.FindAsync("ann", Cancel))!;
        Assert.Equal("a@b", saved.Email);
        Assert.Equal(128, saved.MaximumBitRateKbps);
        Assert.Equal(AccountChange.NotFound, await accounts.ChangeAsync("nobody", account => account, Cancel));
        Assert.Equal(AccountChange.LastAdmin, await accounts.ChangeAsync("ann", account => account with { Roles = AccountRoles.Stream }, Cancel));
    }

    [Fact]
    public async Task AFolderLimitAndAPasswordChangeAreKept()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var accounts = listening.Get<IAccounts>();
        var ann = await listening.AddAccountAsync("ann");

        await accounts.SaveAsync(ann with { MusicRootIds = [1, 3], MaximumBitRateKbps = 128 }, Cancel);
        await accounts.SetPasswordAsync("ann", "new", Cancel);

        var saved = (await accounts.FindAsync("ann", Cancel))!;
        Assert.Equal([1, 3], saved.MusicRootIds);
        Assert.Equal(128, saved.MaximumBitRateKbps);
        Assert.Equal(AccountChange.NotFound, await accounts.SetPasswordAsync("nobody", "x", Cancel));
        var authentication = listening.Get<IAccountAuthentication>();
        Assert.Null(await authentication.VerifyPasswordAsync("ann", "secret", Cancel));
        Assert.NotNull(await authentication.VerifyPasswordAsync("ann", "new", Cancel));
    }

    [Fact]
    public async Task DeletingAnAccountErasesWhatWasItsOwnAndASameNamedAccountStartsEmpty()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        await listening.AddAccountAsync("root", AccountRoles.Admin);
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IHearts>().AddAsync(ann, ["so-1"], Cancel);
        await listening.Get<IRatings>().SetAsync(ann, ["so-1"], 4, Cancel);
        await listening.Get<IPlayHistory>().RecordAsync(ann, [new Play("so-1", "al-1", TestClock.Now)], Cancel);
        await listening.Get<IPlayHistory>().StartPlayingAsync(ann, "so-1", null, "phone", Cancel);
        await listening.Get<IPlaylists>().AddAsync("ann", "Mine", ["so-1"], Cancel);
        await listening.Get<IPlayQueues>().SaveAsync(ann, new PlayQueueState(["so-1"], 0, 0), "phone", Cancel);

        Assert.Equal(AccountChange.Done, await listening.Get<IAccounts>().DeleteAsync("ann", Cancel));
        var again = await listening.AddAccountAsync("ann");

        Assert.NotEqual(ann.Id, again.Id);
        Assert.Empty(await listening.Get<IHearts>().GetHeartedAsync(again, Cancel));
        Assert.Empty(await listening.Get<IRatings>().GetRatingsAsync(again, Cancel));
        Assert.Empty(await listening.Get<IPlayHistory>().GetTalliesAsync(again, Cancel));
        Assert.Empty(await listening.Get<IPlayHistory>().GetPlayingNowAsync(Cancel));
        Assert.Empty(await listening.Get<IPlaylists>().GetAllAsync(Cancel));
        Assert.Null(await listening.Get<IPlayQueues>().FindAsync(again, Cancel));
    }

    [Fact]
    public async Task AccountDeletedMidWriteLosesTheWriteWithoutAnError()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        await listening.AddAccountAsync("root", AccountRoles.Admin);
        var gone = await listening.AddAccountAsync("ann");
        await listening.Get<IAccounts>().DeleteAsync("ann", Cancel);

        await listening.Get<IHearts>().AddAsync(gone, ["so-1"], Cancel);
        await listening.Get<IRatings>().SetAsync(gone, ["so-1"], 4, Cancel);
        await listening.Get<IPlayHistory>().RecordAsync(gone, [new Play("so-1", "al-1", TestClock.Now)], Cancel);
        await listening.Get<IPlayQueues>().SaveAsync(gone, new PlayQueueState(["so-1"], 0, 0), "phone", Cancel);
        var made = await listening.Get<IPlaylists>().AddAsync("ann", "Mine", ["so-1"], Cancel);

        Assert.Equal("Mine", made.Name);
        Assert.Null(await listening.Get<IPlaylists>().FindAsync(made.Id, Cancel));
        Assert.Empty(await listening.Get<IPlaylists>().GetAllAsync(Cancel));
    }

    [Fact]
    public async Task TheFirstAdminIsMadeOnceAndItsPasswordSignsIn()
    {
        await using var listening = await TestListening.CreateAsync(postgres);

        var password = await listening.Services.CreateFirstAdminAsync(Cancel);

        Assert.NotNull(password);
        Assert.Null(await listening.Services.CreateFirstAdminAsync(Cancel));
        var admin = await listening.Get<IAccountAuthentication>().VerifyPasswordAsync("admin", password, Cancel);
        Assert.True(admin!.IsAdmin);
    }

    [Fact]
    public async Task AskingAboutANulFindsNothingAndFailsNowhere()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");

        Assert.Null(await listening.Get<IAccounts>().FindAsync("a\0b", Cancel));
        Assert.Null(await listening.Get<IAccountAuthentication>().VerifyPasswordAsync("a\0b", "x", Cancel));
        Assert.Equal(AccountChange.NotFound, await listening.Get<IAccounts>().DeleteAsync("a\0b", Cancel));
        Assert.Null(await listening.Get<IPlaylists>().FindAsync("pl-\0", Cancel));
        Assert.Null(await listening.Get<IPlaylists>().ChangeAsync("pl-\0", current => Task.FromResult(current), Cancel));
        await listening.Get<IPlaylists>().DeleteAsync("pl-\0", Cancel);
        await listening.Get<IHearts>().RemoveAsync(ann, ["so-\0"], Cancel);
        await listening.Get<IRatings>().SetAsync(ann, ["so-\0"], 0, Cancel);
    }

    [Fact]
    public async Task HeartsComeNewestFirstAndKeepTheTimeTheyWereFirstGiven()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var bob = await listening.AddAccountAsync("bob");
        var hearts = listening.Get<IHearts>();

        await hearts.AddAsync(ann, ["a", "b", "a"], Cancel);
        listening.Clock.Elapsed = TimeSpan.FromHours(1);
        await hearts.AddAsync(ann, ["a", "c"], Cancel);
        await hearts.AddAsync(bob, ["z"], Cancel);
        await hearts.RemoveAsync(ann, ["b", "nothing"], Cancel);

        Assert.Equal(
            [new Heart("c", TestClock.Now.AddHours(1)), new Heart("a", TestClock.Now)],
            await hearts.GetHeartedAsync(ann, Cancel));
        Assert.Single(await hearts.GetHeartedAsync(bob, Cancel));
    }

    [Fact]
    public async Task RatingsReplaceAndZeroRemoves()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var ratings = listening.Get<IRatings>();

        await ratings.SetAsync(ann, ["a", "b", "c"], 3, Cancel);
        await ratings.SetAsync(ann, ["b"], 5, Cancel);
        await ratings.SetAsync(ann, ["c", "nothing"], 0, Cancel);

        Assert.Equal(new Dictionary<string, int> { ["a"] = 3, ["b"] = 5 }, await ratings.GetRatingsAsync(ann, Cancel));
        Assert.Equal(["b", "a"], await ratings.GetHighestRatedAsync(ann, Cancel));
    }

    [Fact]
    public async Task PlaysAddUpBySongAndAlbum()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var bob = await listening.AddAccountAsync("bob");
        var plays = listening.Get<IPlayHistory>();
        var day = TestClock.Now;

        await plays.RecordAsync(ann, [new Play("s1", "a1", day), new Play("s2", "a1", day.AddDays(1)), new Play("s3", "a2", day.AddDays(2))], Cancel);
        await plays.RecordAsync(ann, [new Play("s3", "a2", day.AddDays(3)), new Play("s4", null, day.AddDays(4))], Cancel);
        await plays.RecordAsync(bob, [new Play("s1", "a1", day)], Cancel);

        var tallies = await plays.GetTalliesAsync(ann, Cancel);
        Assert.Equal(new PlayTally(2, day.AddDays(3)), tallies["s3"]);
        Assert.Equal(new PlayTally(1, day.AddDays(4)), tallies["s4"]);
        Assert.Equal(new PlayTally(2, day.AddDays(1)), tallies["a1"]);
        Assert.Equal(new PlayTally(2, day.AddDays(3)), tallies["a2"]);
        Assert.Equal(6, tallies.Count);
        Assert.Equal(["a2", "a1"], await plays.GetMostPlayedAlbumsAsync(ann, Cancel));
        Assert.Equal(["a2", "a1"], await plays.GetRecentlyPlayedAlbumsAsync(ann, Cancel));
    }

    [Fact]
    public async Task PlaylistsKeepTheirOrderAndAreChangedAsGiven()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        await listening.AddAccountAsync("ann");
        var playlists = listening.Get<IPlaylists>();

        var made = await playlists.AddAsync("ann", "zeta", ["b", "a", "b"], Cancel);
        await playlists.AddAsync("ann", "Alpha", [], Cancel);
        listening.Clock.Elapsed = TimeSpan.FromMinutes(5);
        await playlists.ChangeAsync(
            made.Id,
            current => Task.FromResult(current with { Name = "Omega", Comment = "c", IsPublic = true, SongIds = ["a"] }),
            Cancel);

        Assert.Equal(["Alpha", "Omega"], (await playlists.GetAllAsync(Cancel)).Select(playlist => playlist.Name));
        var saved = (await playlists.FindAsync(made.Id, Cancel))!;
        Assert.Equal(["a"], saved.SongIds);
        Assert.Equal("ann", saved.Owner);
        Assert.True(saved.IsPublic);
        Assert.Equal(TestClock.Now, saved.Created);
        Assert.Equal(TestClock.Now.AddMinutes(5), saved.Changed);
        Assert.Equal(["b", "a", "b"], made.SongIds);

        await playlists.DeleteAsync(made.Id, Cancel);
        Assert.Null(await playlists.FindAsync(made.Id, Cancel));
    }

    [Fact]
    public async Task AQueueIsReplacedAsGiven()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var queues = listening.Get<IPlayQueues>();

        Assert.Null(await queues.FindAsync(ann, Cancel));
        await queues.SaveAsync(ann, new PlayQueueState(["a", "b", "a"], 2, 1500), "phone", Cancel);
        listening.Clock.Elapsed = TimeSpan.FromMinutes(1);
        await queues.SaveAsync(ann, new PlayQueueState([], null, 0), "tablet", Cancel);

        Assert.Equal(
            new PlayQueueSave(new PlayQueueState([], null, 0), "tablet", TestClock.Now.AddMinutes(1)),
            await queues.FindAsync(ann, Cancel));
    }

    [Fact]
    public async Task AnAlbumRenamedToItselfLosesNothing()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        await listening.Get<IHearts>().AddAsync(ann, ["same"], Cancel);

        await listening.Get<IAlbumRenames>().RenameAsync("same", "same", Cancel);

        Assert.Single(await listening.Get<IHearts>().GetHeartedAsync(ann, Cancel));
    }

    [Fact]
    public async Task AnAlbumThatMovedKeepsItsHeartsRatingsAndPlays()
    {
        await using var listening = await TestListening.CreateAsync(postgres);
        var ann = await listening.AddAccountAsync("ann");
        var bob = await listening.AddAccountAsync("bob");
        await listening.Get<IHearts>().AddAsync(ann, ["old"], Cancel);
        await listening.Get<IHearts>().AddAsync(bob, ["old", "new"], Cancel);
        await listening.Get<IRatings>().SetAsync(ann, ["old"], 2, Cancel);
        await listening.Get<IRatings>().SetAsync(bob, ["old"], 5, Cancel);
        await listening.Get<IRatings>().SetAsync(bob, ["new"], 1, Cancel);
        await listening.Get<IPlayHistory>().RecordAsync(ann, [new Play("s1", "old", TestClock.Now)], Cancel);

        await listening.Get<IAlbumRenames>().RenameAsync("old", "new", Cancel);

        Assert.Equal(["new"], (await listening.Get<IHearts>().GetHeartedAsync(ann, Cancel)).Select(heart => heart.Id));
        Assert.Equal(["new"], (await listening.Get<IHearts>().GetHeartedAsync(bob, Cancel)).Select(heart => heart.Id));
        Assert.Equal(2, (await listening.Get<IRatings>().GetRatingsAsync(ann, Cancel))["new"]);
        Assert.Equal(1, (await listening.Get<IRatings>().GetRatingsAsync(bob, Cancel))["new"]);
        Assert.Equal(1, (await listening.Get<IPlayHistory>().GetTalliesAsync(ann, Cancel))["new"].Count);
    }
}
