using System.Globalization;
using Fonoteca.Library.Browsing;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Browsing;

internal static class MusicFolderParameter
{
    /// <summary>The root a request is narrowed to, or null where it names none.</summary>
    public static async Task<int?> ReadRootIdAsync(this SubsonicCall call)
    {
        if (call.Parameters.Find("musicFolderId") is not { Length: > 0 } text)
        {
            return null;
        }

        var folders = call.Services.GetRequiredService<ILibraryFolders>();
        var roots = await folders.GetRootsAsync(call.CancellationToken).ConfigureAwait(false);
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
               && roots.Any(root => root.Id == id)
            ? id
            : throw SubsonicException.NotFound("Music folder");
    }
}
