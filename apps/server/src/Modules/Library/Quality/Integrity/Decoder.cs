namespace Fonoteca.Library.Quality.Integrity;

/// <summary>Decodes a file's audio to its end and throws the sound away; only what ffmpeg says of it is kept.</summary>
internal static class Decoder
{
    /// <summary>What is wrong with the file, null where nothing is.</summary>
    public static async Task<string?> FindDamageAsync(string ffmpegPath, string path, CancellationToken cancellationToken)
    {
        var (exitCode, said) = await Ffmpeg.RunAsync(
            ffmpegPath,
            ["-v", "error", "-nostdin", "-xerror", "-protocol_whitelist", "file", "-i", "file:" + path, "-map", "0:a:0", "-f", "null", "-"],
            cancellationToken).ConfigureAwait(false);
        return IntegrityRule.Damage(exitCode, said);
    }
}
