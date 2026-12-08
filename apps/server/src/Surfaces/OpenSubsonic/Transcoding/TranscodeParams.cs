using System.Globalization;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Transcoding;
using Fonoteca.OpenSubsonic.Retrieval;

namespace Fonoteca.OpenSubsonic.Transcoding;

/// <summary>
/// What a decision settled, as the word a client hands back to <c>getTranscodeStream</c>. It holds
/// for that song as the file then was: signed over the file's date and size, so a changed file voids it.
/// A null <see cref="Format"/> is the file as it is.
/// </summary>
internal sealed record TranscodeParams(TranscodeFormat? Format, int Kbps, int? Channels, int? SampleRate, int? BitDepth)
{
    private const string Purpose = "getTranscodeStream";
    private const string Original = "raw";

    public static TranscodeParams Of(TranscodeTarget? target) => target is null
        ? new(null, 0, null, null, null)
        : new(
            target.Format,
            target.Format.IsLossless ? 0 : (int)(target.Audio.BitRate!.Value / 1000),
            target.Audio.Channels,
            target.Audio.SampleRate,
            target.Audio.BitDepth);

    public string Seal(SignedLinks links, string songId, SongFile file) => links.Seal(
        Purpose,
        Subject(songId, file),
        Format?.Suffix ?? Original,
        Text(Kbps),
        Text(Channels),
        Text(SampleRate),
        Text(BitDepth));

    public static TranscodeParams? Open(SignedLinks links, string songId, SongFile file, string word) =>
        links.Open(Purpose, Subject(songId, file), word) is { } values
            ? new(
                values[0] == Original ? null : TranscodeFormat.FindTarget(values[0]),
                Number(values[1]) ?? 0,
                Number(values[2]),
                Number(values[3]),
                Number(values[4]))
            : null;

    // The size too: a file put in the place of another can keep its time.
    private static string Subject(string songId, SongFile file)
    {
        var info = new FileInfo(file.FullPath);
        return string.Create(CultureInfo.InvariantCulture, $"{info.LastWriteTimeUtc.Ticks}:{info.Length}:{songId}");
    }

    private static string Text(int? number) => number?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static int? Number(string text) =>
        text.Length > 0 ? int.Parse(text, CultureInfo.InvariantCulture) : null;
}
