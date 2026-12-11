using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Index;

/// <summary>A <see cref="MusicScope"/> as the two values hand-written SQL tests: <c>(all or "RootId" = any(ids))</c>.</summary>
internal readonly record struct RootFilter(bool All, int[] Ids)
{
    public static RootFilter Of(MusicScope scope) => new(scope.RootIds is null, scope.RootIds?.ToArray() ?? []);
}
