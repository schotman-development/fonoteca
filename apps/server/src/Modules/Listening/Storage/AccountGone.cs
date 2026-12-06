using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fonoteca.Listening.Storage;

/// <summary>
/// An account deleted while one of its requests is still writing leaves nothing to keep the write
/// for, so the write is dropped rather than failed.
/// </summary>
internal static class AccountGone
{
    public static async Task IgnoreAsync(Func<Task> write)
    {
        try
        {
            await write().ConfigureAwait(false);
        }
        catch (Exception exception) when (IsMissingAccount(exception))
        {
        }
    }

    private static bool IsMissingAccount(Exception exception) =>
        exception is DbUpdateException { InnerException: var inner }
            ? IsMissingAccount(inner!)
            : exception is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };
}
