namespace Fonoteca.Library.Quality.Integrity;

/// <summary>
/// The probe pass: decodes every file whose integrity is not known for its current size and time.
/// It never starts by itself, and ends at once if ffmpeg cannot start, marking nothing.
/// </summary>
public interface ILibraryIntegrity
{
    /// <summary>Starts the pass where it is not running; it is not waited for.</summary>
    void Wake();
}
