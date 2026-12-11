using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Playlists;

/// <summary>
/// The playlists, which are files at the top of the first music root: every change is made to the file
/// and every read is of it, so another program's edit is believed. A change is refused with
/// <see cref="PlaylistRefusedException"/> where file writes are off or the root looks unmounted. What is
/// outside the scope's roots is a line the library does not hold.
/// </summary>
public interface ILibraryPlaylists
{
    /// <summary>In name order, no case.</summary>
    Task<IReadOnlyList<PlaylistRecord>> GetAllAsync(MusicScope scope, CancellationToken cancellationToken);

    Task<PlaylistRecord?> FindAsync(string playlistId, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>A new, empty static playlist. Two of one name are two files.</summary>
    Task<PlaylistRecord> CreateAsync(string name, string? owner, bool isPrivate, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the playlist as it is when its turn comes; null where there is none. A rename moves the
    /// file, so the record has the new id. Songs of a smart playlist cannot be changed.
    /// </summary>
    Task<PlaylistRecord?> ChangeAsync(
        string playlistId,
        MusicScope scope,
        Func<PlaylistRecord, Task<PlaylistChange>> change,
        CancellationToken cancellationToken);

    /// <summary>A move of the file to the trash; false where there is none.</summary>
    Task<bool> DeleteAsync(string playlistId, CancellationToken cancellationToken);

    /// <summary>Runs unsaved rules.</summary>
    /// <exception cref="PlaylistRefusedException">The rules are not ones the library can run.</exception>
    Task<SmartPreview> PreviewAsync(SmartRules rules, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>A smart playlist, written whole; with file writes off a dry run that saves nothing.</summary>
    Task<SmartSaveResult> CreateSmartAsync(string name, SmartRules rules, string? owner, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>Null where there is no such smart playlist.</summary>
    Task<SmartSaveResult?> SaveRulesAsync(string playlistId, SmartRules rules, MusicScope scope, CancellationToken cancellationToken);

    /// <summary>The fields a rule can test, with the formats and genres the library holds as choices.</summary>
    Task<IReadOnlyList<SmartField>> GetSmartFieldsAsync(MusicScope scope, CancellationToken cancellationToken);
}
