namespace Fonoteca.Similarity.Storage;

/// <summary>What the model heard in one song; no <see cref="Values"/> is a song it could not listen to.</summary>
internal sealed class VectorRow
{
    public required string SongId { get; init; }

    /// <summary>The model that made it: vectors of two models are never compared.</summary>
    public required string Model { get; set; }

    /// <summary>Unit length, so the cosine of two is their dot product.</summary>
    public float[]? Values { get; set; }

    public required DateTimeOffset HeardAt { get; set; }
}
