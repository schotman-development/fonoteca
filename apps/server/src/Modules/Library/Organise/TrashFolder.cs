namespace Fonoteca.Library.Organise;

internal static class TrashFolder
{
    /// <summary>A place of its own in the trash for one thing, so that two of one name never meet.</summary>
    /// <exception cref="FileManagerRefusedException">No trash folder is set.</exception>
    public static string PlaceFor(LibraryOptions options, string name) =>
        options.TrashPath is { } trash
            ? Path.Combine(trash, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}", name)
            : throw new FileManagerRefusedException(ManageRefusal.NoTrash, "No trash folder is set");
}
