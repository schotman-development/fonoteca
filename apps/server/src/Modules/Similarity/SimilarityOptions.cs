namespace Fonoteca.Similarity;

/// <summary>Where the model and the program that runs it are; either empty means no song is listened to.</summary>
public sealed class SimilarityOptions
{
    /// <summary>The interpreter of the Python environment Essentia is installed in.</summary>
    public string PythonPath { get; set; } = "";

    /// <summary>The Discogs-EffNet graph file; its name, without the extension, tags what it made.</summary>
    public string ModelPath { get; set; } = "";

    /// <summary>How long one song may take to be listened to.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

    internal bool IsListening => PythonPath.Length > 0 && ModelPath.Length > 0;

    internal string Model => Path.GetFileNameWithoutExtension(ModelPath);
}
