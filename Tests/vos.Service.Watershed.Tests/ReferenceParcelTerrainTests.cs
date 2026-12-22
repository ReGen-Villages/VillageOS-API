using FluentAssertions;
using vos.Service.Watershed.Terrain;
using Xunit;
using static vos.Service.Watershed.Tests.ReferenceParcel;

namespace vos.Service.Watershed.Tests;

public class ReferenceParcelTerrainTests
{
    private const double RecordedHollowLeastDepthMetres = 0.5;
    private static readonly TerrainAnalysisResult Analysed = TerrainAnalysis.Of(Recorded.Surface);

    [Fact]
    public void Every_cells_slope_aspect_drainage_and_hollow_is_as_recorded_at_the_true_cell()
    {
        var shown = Recorded.AtTrueCell;

        Analysed.SlopePercent.Should().Equal(shown.SlopePercent, (port, recorded) => Math.Abs(port - recorded) < 1e-4);
        Analysed.AspectDegrees.Should().Equal(shown.AspectDegrees,
            (port, recorded) => recorded < 0 ? double.IsNaN(port) : Math.Abs(port - recorded) < 1e-3);
        Analysed.DrainageAreaHectares.Should().Equal(
            shown.DrainageCells.Select(cells => cells * Analysed.CellHectares), (port, recorded) => Math.Abs(port - recorded) < 1e-9);
        Analysed.HollowDepthMetres.Should().Equal(shown.HollowDepthMetres, (port, recorded) => Math.Abs(port - recorded) < 1e-4);
    }

    [Fact]
    public void Its_figures_are_as_recorded_at_the_recordings_rounding()
    {
        var figures = Analysed.Figures;
        var shown = Recorded.AtTrueCell.Stats;

        Analysed.CellsCounted.Should().HaveCount(shown.Cells);
        RoundedAsRecorded(figures.AreaHectares).Should().Be(shown.AreaHa);
        (RoundedAsRecorded(figures.LowestMetres), RoundedAsRecorded(figures.HighestMetres), RoundedAsRecorded(figures.MeanMetres))
            .Should().Be((shown.Min, shown.Max, shown.Mean));
        (RoundedAsRecorded(figures.SlopeMeanPercent), RoundedAsRecorded(figures.SlopeMedianPercent),
            RoundedAsRecorded(figures.SlopeNinetiethPercentilePercent)).Should().Be((shown.SlopeMean, shown.SlopeMedian, shown.SlopeP90));
        RoundedAsRecorded(Analysed.HollowHectaresFrom(RecordedHollowLeastDepthMetres)).Should().Be(shown.DepressionHa);
        figures.LowestCell.Should().Be(shown.Lowest.K);
    }

    [Fact]
    public void Of_its_figures_the_recorded_whole_metre_cell_moves_only_the_area()
    {
        var figures = Analysed.Figures;
        var shown = Recorded.AtWholeMetreCell.Stats;

        (shown.AreaHa, RoundedAsRecorded(figures.AreaHectares)).Should().Be((61.8, 62.1));
        (shown.Min, shown.Max, shown.Mean, shown.SlopeMean, shown.SlopeMedian, shown.SlopeP90, shown.DepressionHa).Should().Be((
            RoundedAsRecorded(figures.LowestMetres), RoundedAsRecorded(figures.HighestMetres), RoundedAsRecorded(figures.MeanMetres),
            RoundedAsRecorded(figures.SlopeMeanPercent), RoundedAsRecorded(figures.SlopeMedianPercent),
            RoundedAsRecorded(figures.SlopeNinetiethPercentilePercent), RoundedAsRecorded(Analysed.HollowHectaresFrom(RecordedHollowLeastDepthMetres))));
    }
}
