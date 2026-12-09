namespace Fonoteca.Acquisition.Download;

/// <summary>
/// What an id from a provider, or one a client names for it, must be before it goes into a URL:
/// <c>.</c> and <c>..</c> are collapsed by URL handling and so reach another route.
/// </summary>
internal static class ProviderIds
{
    public const int MaximumLength = 200;

    public static bool IsValid(string? id) =>
        !string.IsNullOrWhiteSpace(id)
        && id.Length <= MaximumLength
        && id is not ("." or "..")
        && !id.Any(char.IsControl);
}
