using System.Text;

namespace Fonoteca.Library.Identify;

/// <summary>
/// Whether the album's title for a track is the file's own. Only identical text is kept: a typographic
/// apostrophe, a capital or a space is what the album states and what filing would write.
/// </summary>
public static class TitleChange
{
    public static bool IsCorrected(string? fileTitle, string albumTitle) =>
        !string.Equals((fileTitle ?? "").Normalize(NormalizationForm.FormC).Trim(), albumTitle.Normalize(NormalizationForm.FormC).Trim(), StringComparison.Ordinal);
}
