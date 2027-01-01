using FluentAssertions;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;
using static vos.Service.Ecotone.Tests.RecordedVillage;

namespace vos.Service.Ecotone.Tests;

public class WholeSewerTests
{
    private const double Tolerance = 1e-6;

    // One person sends one litre a second, so that the people are the flow.
    private static readonly SewerAssumptions Assumptions = new(86_400, 0.013, 1.2, 6, 2.5, 0.75, 100, 1, double.MaxValue, 1, 0, 40);
    private static readonly PipeSize[] Sizes = [new(200, 0.5), new(250, 0.375), new(315, 0.27), new(400, 0.2)];

    [Theory]
    [MemberData(nameof(Numbers), MemberType = typeof(RecordedVillage))]
    public void Every_pipe_keeps_its_cover_at_each_point_of_its_line(int village)
    {
        foreach (var pipe in SewerOf(All[village]).Pipes)
            DepthsAlong(pipe).Min().Should().BeGreaterThanOrEqualTo(DepthUnderTheLeastCover(pipe) - Tolerance);
    }

    [Theory]
    [MemberData(nameof(Numbers), MemberType = typeof(RecordedVillage))]
    public void No_pipe_starts_above_one_that_arrives_or_is_narrower(int village)
    {
        var pipes = SewerOf(All[village]).Pipes;

        foreach (var pipe in pipes)
            foreach (var arriving in ArrivingAt(pipe, pipes))
            {
                pipe.DiameterMillimetres.Should().BeGreaterThanOrEqualTo(arriving.DiameterMillimetres);
                if (!arriving.NeedsAPumpAtItsEnd) StartLevel(pipe).Should().BeLessThanOrEqualTo(EndLevel(arriving) + Tolerance);
            }
    }

    [Theory]
    [MemberData(nameof(Numbers), MemberType = typeof(RecordedVillage))]
    public void A_pipe_lies_deeper_than_its_cover_asks_only_to_take_one_that_arrives(int village)
    {
        var pipes = SewerOf(All[village]).Pipes;

        foreach (var pipe in pipes.Where(pipe => DepthsAlong(pipe).Min() > DepthUnderTheLeastCover(pipe) + Tolerance))
            ArrivingAt(pipe, pipes).Should().Contain(arriving => Math.Abs(EndLevel(arriving) - StartLevel(pipe)) <= Tolerance);
    }

    [Theory]
    [MemberData(nameof(Numbers), MemberType = typeof(RecordedVillage))]
    public void The_sewage_of_every_joined_home_arrives_at_the_end_point(int village)
    {
        var reference = All[village];
        var sewer = SewerOf(reference);
        var endPoint = PointOf(reference.Entrances[0]);

        sewer.Pipes.Where(pipe => StreetLine.Distance(pipe.Line[^1], endPoint) < 0.01).Sum(pipe => pipe.PeakFlowLitresPerSecond)
            .Should().BeApproximately(reference.Plots.Sum(plot => plot.Homes) - sewer.HomesNotJoined, Tolerance);
    }

    private static GravitySewer SewerOf(RecordedVillage village) =>
        GravitySewer.Of(
            village.DrawnStreets(), [.. village.Plots.Select(plot => new SewagePlace(PointOf(plot.Point), plot.Homes, plot.Homes))],
            PointOf(village.Entrances[0]), point => HeightAt(point), Sizes, Assumptions)!;

    private static double HeightAt(PlanePoint point) => 3 * Math.Sin(point.X / 60) + 2 * Math.Cos(point.Y / 45) + point.X / 100;

    private static IEnumerable<SewerPipe> ArrivingAt(SewerPipe pipe, IReadOnlyList<SewerPipe> pipes) =>
        pipes.Where(other => other.Line[^1] == pipe.Line[0]);

    private static double StartLevel(SewerPipe pipe) => HeightAt(pipe.Line[0]) - pipe.StartDepthMetres;

    private static double EndLevel(SewerPipe pipe) => HeightAt(pipe.Line[^1]) - pipe.EndDepthMetres;

    private static double DepthUnderTheLeastCover(SewerPipe pipe) => Assumptions.LeastCoverMetres + pipe.DiameterMillimetres / 1000;

    private static List<double> DepthsAlong(SewerPipe pipe)
    {
        var depths = new List<double> { pipe.StartDepthMetres };
        var level = StartLevel(pipe);
        for (var at = 1; at < pipe.Line.Count; at++)
        {
            level -= StreetLine.Distance(pipe.Line[at - 1], pipe.Line[at]) * pipe.GradientPercent / 100;
            depths.Add(HeightAt(pipe.Line[at]) - level);
        }

        return depths;
    }
}
