using Fonoteca.Library.Quality.Analysis;

namespace Fonoteca.Library.Tests;

public sealed class AnalysisRuleTests
{
    private const string Said = """
        [Parsed_ebur128_0 @ 0x1] Summary:

          Integrated loudness:
            I:         -21.8 LUFS
            Threshold: -31.8 LUFS

          Sample peak:
            Peak:      -18.1 dBFS
        [Parsed_astats_1 @ 0x2] Overall
        [Parsed_astats_1 @ 0x2] Bit depth: 12/16/16/16
        """;

    [Fact]
    public void TheThreeFiguresAreReadFromWhatFfmpegSaid()
    {
        var measurement = AnalysisRule.Parse(0, Said);

        Assert.Equal(new Measurement(-21.8, -18.1, 16), measurement);
    }

    [Fact]
    public void SilenceIsNoFigureAndAFailedDecodeIsNoMeasurement()
    {
        var silence = Said.Replace("-21.8 LUFS", "-inf LUFS", StringComparison.Ordinal).Replace("-18.1 dBFS", "-inf dBFS", StringComparison.Ordinal);

        Assert.Equal(new Measurement(null, null, 16), AnalysisRule.Parse(0, silence));
        Assert.Null(AnalysisRule.Parse(1, Said));
        Assert.Null(AnalysisRule.Parse(0, "nothing of interest"));
    }

    [Theory]
    [InlineData(0.0, true)]
    [InlineData(0.3, true)]
    [InlineData(-0.1, false)]
    [InlineData(null, false)]
    public void AFileWhoseLoudestSampleReachesFullScaleIsClipped(double? peak, bool expected) =>
        Assert.Equal(expected, AnalysisRule.IsClipped(peak));
}
