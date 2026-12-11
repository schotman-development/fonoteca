namespace Fonoteca.Library.Writing;

public sealed record FieldChange(TagField Field, IReadOnlyList<string> From, IReadOnlyList<string> To);

/// <summary>What one file would change: nothing is a file already saying what was asked.</summary>
public sealed record FilePlan(string SongId, string Path, IReadOnlyList<FieldChange> Changes);

/// <summary>The "what changes" view: every file that would differ, with each field's value before and after.</summary>
/// <param name="Unreadable">Files asked about that are not on disk or whose tags cannot be read: they are neither planned nor written.</param>
public sealed record TagPlan(IReadOnlyList<FilePlan> Files, IReadOnlyList<string> Unreadable)
{
    public bool IsEmpty => Files.Count == 0;

    /// <summary>"Genre on 9 files; Title on 1 file", the fields in the order of <see cref="TagField"/>.</summary>
    public string Describe() =>
        string.Join("; ", Files.SelectMany(file => file.Changes.Select(change => change.Field))
            .CountBy(field => field)
            .OrderBy(counted => counted.Key)
            .Select(counted => $"{counted.Key} on {counted.Value} {(counted.Value == 1 ? "file" : "files")}"));
}
