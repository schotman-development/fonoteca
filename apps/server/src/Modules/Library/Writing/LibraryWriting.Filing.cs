using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Writing;

internal sealed partial class LibraryWriting
{
    /// <summary>The filing's journal entries are written by this name: the question that asked has no account behind it.</summary>
    private const string FilingBy = "filing";

    public async Task<FilingWriteResult?> WriteFilingAsync(FolderFiling filing, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var keys = filing.Files.Select(file => file.FileKey).ToArray();
        var rows = await context.Songs.AsNoTracking()
            .Where(song => song.FolderId == filing.FolderId && keys.Contains(song.Key))
            .ToDictionaryAsync(song => song.Key, cancellationToken)
            .ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return null;
        }

        var edits = filing.Files.Where(file => rows.ContainsKey(file.FileKey)).Select(file => (rows[file.FileKey], file.Edit)).ToList();
        foreach (var (_, edit) in edits)
        {
            Refuse(edit);
        }

        if (filing.ToFolder is not null)
        {
            await files.EnsureFreeAsync(filing.FolderId, filing.ToFolder, cancellationToken).ConfigureAwait(false);
        }

        var tags = await WriteAsync(edits, FilingBy, cancellationToken).ConfigureAwait(false);
        if (tags.Outcome == WriteOutcome.DryRun || filing.ToFolder is null || tags.Refused.Count > 0)
        {
            return new FilingWriteResult(tags, null);
        }

        var moved = await files.FileFolderAsync(filing.FolderId, filing.ToFolder, FilingBy, cancellationToken).ConfigureAwait(false);
        return new FilingWriteResult(tags, moved?.Path);
    }
}
