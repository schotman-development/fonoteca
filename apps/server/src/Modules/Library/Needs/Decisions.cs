using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Needs;

/// <summary>Reads and keeps a person's answers, one per question.</summary>
internal static class Decisions
{
    public const string Unidentified = "unidentified";
    public const string Duplicates = "duplicates";
    public const string Incomplete = "incomplete";
    public const string Damaged = "damaged";

    public static async Task<Dictionary<string, DecisionRow>> ReadAsync(
        this LibraryDbContext context,
        string kind,
        CancellationToken cancellationToken) =>
        await context.Decisions.AsNoTracking()
            .Where(row => row.Kind == kind)
            .ToDictionaryAsync(row => row.Subject, cancellationToken)
            .ConfigureAwait(false);

    /// <summary>A second answer replaces the first.</summary>
    public static async Task KeepAsync(
        this LibraryDbContext context,
        string kind,
        string subject,
        string answer,
        string basis,
        CancellationToken cancellationToken)
    {
        await context.Decisions.Where(row => row.Kind == kind && row.Subject == subject)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        context.Decisions.Add(new DecisionRow
        {
            Kind = kind,
            Subject = subject,
            Answer = answer,
            Basis = basis,
            DecidedUtc = DateTimeOffset.UtcNow,
        });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
