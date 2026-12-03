using System.Globalization;
using Fonoteca.Library.Browsing;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Browsing;

internal static class MusicFolderParameter
{
    /// <summary>
    /// What a request looks in: the root it names, which has to be one the caller may see, else all
    /// the caller may see.
    /// </summary>
    public static async Task<MusicScope> ReadScopeAsync(this SubsonicCall call)
    {
        if (call.Parameters.Find("musicFolderId") is not { Length: > 0 } text)
        {
            return call.Scope;
        }

        var folders = call.Services.GetRequiredService<ILibraryFolders>();
        var roots = await folders.GetRootsAsync(call.CancellationToken).ConfigureAwait(false);
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
               && roots.Any(root => root.Id == id)
               && call.Scope.Holds(id)
            ? new MusicScope([id])
            : throw SubsonicException.NotFound("Music folder");
    }
}
