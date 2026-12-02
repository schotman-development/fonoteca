using Fonoteca.OpenSubsonic.Authentication;

namespace Fonoteca.OpenSubsonic.Tests;

public class SignInLimiterTests
{
    private const string Found = "account";

    [Fact]
    public async Task A_burst_on_a_new_key_is_checked_no_more_than_the_maximum()
    {
        for (var round = 0; round < 200; round++)
        {
            using var limiter = new SignInLimiter();
            var checks = 0;

            await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() => limiter.CheckAsync<string>(
                "key",
                async () =>
                {
                    Interlocked.Increment(ref checks);
                    await Task.Yield();
                    return null;
                },
                TestContext.Current.CancellationToken))));

            Assert.Equal(SignInLimiter.MaximumFailures, checks);
        }
    }

    [Fact]
    public async Task One_key_locked_out_leaves_the_others_alone()
    {
        using var limiter = new SignInLimiter();
        for (var attempt = 0; attempt < SignInLimiter.MaximumFailures; attempt++)
        {
            await Check(limiter, "address\nJOE", null);
        }

        Assert.Null(await Check(limiter, "address\nJOE", Found));
        Assert.Equal(Found, await Check(limiter, "address\nANN", Found));
        Assert.Equal(Found, await Check(limiter, "elsewhere\nJOE", Found));
    }

    private static Task<string?> Check(SignInLimiter limiter, string key, string? answer) =>
        limiter.CheckAsync(key, () => Task.FromResult(answer), TestContext.Current.CancellationToken);
}
