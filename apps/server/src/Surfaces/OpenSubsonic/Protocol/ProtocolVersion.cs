using System.Globalization;

namespace Fonoteca.OpenSubsonic.Protocol;

/// <summary>
/// The REST API version served, and the spec's compatibility rule: the same major version, and a
/// client minor version no higher than the server's. The third part never counts.
/// </summary>
public static class ProtocolVersion
{
    public const string Current = "1.16.1";

    private const int Major = 1;
    private const int Minor = 16;

    public static void EnsureSupported(string clientVersion)
    {
        var parts = clientVersion.Split('.');
        if (parts.Length < 2 || !TryParse(parts[0], out var major) || !TryParse(parts[1], out var minor))
        {
            throw new SubsonicException(SubsonicErrorCode.Generic, "Invalid protocol version.");
        }

        if (major < Major)
        {
            throw new SubsonicException(
                SubsonicErrorCode.ClientTooOld,
                "Incompatible Subsonic REST protocol version. Client must upgrade.");
        }

        if (major > Major || minor > Minor)
        {
            throw new SubsonicException(
                SubsonicErrorCode.ServerTooOld,
                "Incompatible Subsonic REST protocol version. Server must upgrade.");
        }
    }

    private static bool TryParse(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
}
