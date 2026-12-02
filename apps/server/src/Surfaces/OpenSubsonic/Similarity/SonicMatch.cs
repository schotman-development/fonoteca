using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.Similarity;

public sealed record SonicMatch
{
    public required Child Entry { get; init; }
    public required double Similarity { get; init; }
}
