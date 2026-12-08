using Fonoteca.Library.Browsing;
using Fonoteca.Library.Retrieval;
using Fonoteca.Listening.Accounts;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>
/// One song of 25 seconds on disk, <c>so-1</c>, one the library still lists whose file is gone,
/// <c>so-gone</c>, a cover, a picture of <c>joe</c> and the lyrics.
/// </summary>
internal sealed class SampleMedia : IMediaFiles, IAvatars
{
    public const int Seconds = 25;
    public const int SongKbps = 705;

    public static readonly byte[] Picture = [0x89, 0x50, 0x4E, 0x47];

    private static readonly Lazy<string> SongPath = new(WriteSong);

    private static readonly Lazy<string> LockedPath = new(WriteLocked);

    // A copy of its own: a test moves its time, which others signing the song must not see.
    private static readonly Lazy<string> ChangingPath = new(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "changing song.wav");
        File.Copy(SongPath.Value, path, overwrite: true);
        return path;
    });

    public static byte[] SongBytes => File.ReadAllBytes(SongPath.Value);

    public static void TouchChangingSong() =>
        File.SetLastWriteTimeUtc(ChangingPath.Value, File.GetLastWriteTimeUtc(ChangingPath.Value).AddMinutes(1));

    /// <summary>Another file in the place of the changing song, its time put back.</summary>
    public static void ReplaceChangingSongKeepingItsTime()
    {
        var time = File.GetLastWriteTimeUtc(ChangingPath.Value);
        File.AppendAllText(ChangingPath.Value, "x");
        File.SetLastWriteTimeUtc(ChangingPath.Value, time);
    }

    /// <summary>Makes everything here lie in the first root, so a scope without it finds nothing.</summary>
    public bool LivesInFirstRoot { get; init; }

    private bool Holds(MusicScope scope) => !LivesInFirstRoot || scope.Holds(1);

    /// <summary>The size each cover was asked at.</summary>
    public List<int?> AskedSizes { get; } = [];

    public Task<SongFile?> FindSongFileAsync(string songId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(!Holds(scope) ? null : songId switch
        {
            "so-1" => Song(SongPath.Value),
            "so-gone" => Song(SongPath.Value + ".gone"),
            "so-locked" => Song(LockedPath.Value),
            "so-unmeasured" => Song(SongPath.Value) with { Duration = null },

            // Said to hold more than it does, so that what is asked of ffmpeg shows in what comes out.
            "so-wide" => Song(SongPath.Value) with { Channels = 2, BitDepth = 24 },

            // Tagged longer than its audio, so the last segments of its playlist lie past the end.
            "so-overlong" => Song(SongPath.Value) with { Duration = TimeSpan.FromSeconds(Seconds * 2) },
            "so-changing" => Song(ChangingPath.Value),
            _ => null,
        });

    public Task<CoverImage?> FindCoverAsync(string coverId, int? size, MusicScope scope, CancellationToken cancellationToken)
    {
        AskedSizes.Add(size);
        return Task.FromResult(coverId == "al-1" && Holds(scope)
            ? new CoverImage(Picture, "image/png", SampleLibrary.Changed)
            : null);
    }

    public Task<SongLyrics?> FindLyricsAsync(
        string? artist,
        string? title,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult(title == "Taxman" && Holds(scope) ? new SongLyrics("The Beatles", "Taxman", "One, two\nthree") : null);

    public Task<IReadOnlyList<LyricsTrack>?> FindSongLyricsAsync(
        string songId,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Task.FromResult(!Holds(scope) ? null : songId switch
        {
            "so-1" => SampleLyrics.Tracks,
            "so-odd" => SampleLyrics.Odd,
            "so-gone" => (IReadOnlyList<LyricsTrack>)[],
            _ => null,
        });

    public Task<Avatar?> FindAsync(string username, CancellationToken cancellationToken) =>
        Task.FromResult(username == SurfaceUnderTest.Username ? new Avatar(Picture, "image/png") : null);

    public Task SetAsync(Account account, Avatar avatar, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task RemoveAsync(Account account, CancellationToken cancellationToken) => throw new NotSupportedException();

    private static SongFile Song(string path) =>
        new(path, "wav", "audio/wav", SongKbps, TimeSpan.FromSeconds(Seconds))
        {
            Codec = "pcm_s16le",
            Channels = 1,
            SampleRate = 44100,
            BitDepth = 16,
        };

    // A file nobody may read.
    private static string WriteLocked()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "locked song.wav");
        if (!File.Exists(path))
        {
            File.WriteAllText(path, "locked");
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.None);
        }

        return path;
    }

    // A tone in 16-bit mono PCM, written once for the whole run into the build's own folder.
    private static string WriteSong()
    {
        const int Rate = 44100;
        const int HeaderBytes = 36;
        var samples = Rate * Seconds;
        var path = Path.Combine(AppContext.BaseDirectory, "sample song.wav");
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(HeaderBytes + (samples * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (var sample = 0; sample < samples; sample++)
        {
            writer.Write((short)(8000 * Math.Sin(sample * 2 * Math.PI * 440 / Rate)));
        }

        return path;
    }
}
