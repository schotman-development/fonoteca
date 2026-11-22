using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// Stars: <c>setRating</c>, kept in <see cref="Rating"/>.
/// </summary>
/// <remarks>
/// A rating is the signed-in account's alone (ADR 0018) and is given to what a
/// heart is, except a composition, which the protocol has no rating for: a
/// song, an album or an artist. <c>rating=0</c> takes it away. The
/// <c>comment</c> role, the protocol's "comments and ratings", is what may
/// give one; this server has no comments.
/// </remarks>
public static partial class SubsonicEndpoints
{
    private static async Task<IResult> SetRating(
        HttpContext http,
        FonotecaDbContext db,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (!May(http, AccountRoles.Comment)) return NotAuthorized();
        if (Missing(http, "id", "rating") is { } missing) return missing;

        if (!int.TryParse(Text(http, "rating"), out var stars) || stars is < 0 or > Rating.Highest)
        {
            return SubsonicResult.Error(0, $"rating is {Rating.Lowest} to {Rating.Highest} stars, or 0 to remove it.");
        }

        if (await LoveTargetAsync(db, Text(http, "id")!, includeCompositions: false, cancellationToken).ConfigureAwait(false) is not { } target)
        {
            return SubsonicResult.Error(70, "No such song, album or artist.");
        }

        if (stars == 0)
        {
            await RemoveRatingAsync(db, target, cancellationToken).ConfigureAwait(false);

            return SubsonicResult.Ok();
        }

        // A double tap sends the same request twice at once: the one that
        // loses the insert asks again once, and finds the row to change.
        for (var attempt = 0; ; attempt++)
        {
            var rating = await Ratings(db, target).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

            if (rating is null)
            {
                db.Ratings.Add(new Rating
                {
                    Id = Guid.CreateVersion7(),
                    RecordingId = target.RecordingId,
                    MediaFileId = target.MediaFileId,
                    ReleaseGroupId = target.ReleaseGroupId,
                    ArtistId = target.ArtistId,
                    AccountId = db.AccountId!.Value,
                    Value = stars,
                    RatedUtc = StoreTime.ToStorePrecision(clock.UtcNow),
                });
            }
            else
            {
                rating.Value = stars;
                rating.RatedUtc = StoreTime.ToStorePrecision(clock.UtcNow);
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                // The song's one rating is its recording's, so a copy's own, given before it was identified, goes.
                if (target.RecordingId is { } song) await RemoveCopyRatingsAsync(db, song, cancellationToken).ConfigureAwait(false);

                return SubsonicResult.Ok();
            }
            catch (DbUpdateException cause) when (attempt == 0 && cause.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    private static async Task RemoveRatingAsync(FonotecaDbContext db, Love target, CancellationToken cancellationToken)
    {
        await Ratings(db, target).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        if (target.RecordingId is { } song) await RemoveCopyRatingsAsync(db, song, cancellationToken).ConfigureAwait(false);
    }

    private static async Task RemoveCopyRatingsAsync(FonotecaDbContext db, RecordingId song, CancellationToken cancellationToken) =>
        await db.Ratings
            .Where(rating => db.MediaFiles.Any(file => file.Id == rating.MediaFileId && file.RecordingId == song))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

    private static IQueryable<Rating> Ratings(FonotecaDbContext db, Love target) => target switch
    {
        { RecordingId: { } recording } => db.Ratings.Where(rating => rating.RecordingId == recording),
        { MediaFileId: { } file } => db.Ratings.Where(rating => rating.MediaFileId == file),
        { ReleaseGroupId: { } album } => db.Ratings.Where(rating => rating.ReleaseGroupId == album),
        _ => db.Ratings.Where(rating => rating.ArtistId == target.ArtistId),
    };
}
