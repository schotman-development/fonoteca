namespace Fonoteca.Listening.Storage;

/// <summary>
/// PostgreSQL text holds no NUL, and a query asking for one fails where an answer of "nothing like
/// that is stored" is the true one.
/// </summary>
internal static class Nul
{
    public static bool In(string text) => text.Contains('\0');
}
