using FluentAssertions;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Ecotone.Tests;

// 130.4 litres of sewage a person a day. A pipe of 200 mm at its least fall carries 21 litres a second, one of 250 mm 33.
public class GravitySewerTests
{
    private static readonly PipeSize[] Sizes = [new(200, 0.5), new(250, 0.375), new(315, 0.27)];
    private static readonly SewerAssumptions Assumptions = new(130.4, 0.013, 1.2, 6, 2.5, 0.75, 100, 5, 500, 4.25, 1 / 6d, 40);
    private static readonly PlanePoint End = new(0, 0);

    private static Street StreetOf(params (double X, double Y)[] line) => new([.. line.Select(corner => new PlanePoint(corner.X, corner.Y))], 8);

    private static SewagePlace PeopleAt(double x, double y, double people, int homes = 1) => new(new(x, y), homes, people);

    private static GravitySewer? SewerOf(IReadOnlyList<Street> streets, IReadOnlyList<SewagePlace> places, Func<PlanePoint, double?>? heightAt = null) =>
        GravitySewer.Of(streets, places, End, heightAt ?? (_ => 0), Sizes, Assumptions);

    [Fact]
    public void On_flat_ground_a_pipe_starts_under_its_cover_and_falls_at_its_least_gradient()
    {
        var pipe = SewerOf([StreetOf((0, 0), (100, 0))], [PeopleAt(100, 10, 100)])!.Pipes.Should().ContainSingle().Subject;

        (pipe.LengthMetres, pipe.DiameterMillimetres).Should().Be((100, 200));
        pipe.GradientPercent.Should().BeApproximately(0.5, 1e-9);
        pipe.StartDepthMetres.Should().BeApproximately(1.4, 1e-9);
        pipe.EndDepthMetres.Should().BeApproximately(1.9, 1e-9);
        pipe.PeakFlowLitresPerSecond.Should().BeApproximately(100 * 130.4 / 86_400 * 5, 1e-9);
        (pipe.NeedsAPumpAtItsEnd, pipe.CarriesItsPeakFlow).Should().Be((false, true));
    }

    [Theory]
    [InlineData(500, 200, 3.773)]
    [InlineData(5_000, 250, 24.527)]
    public void More_people_need_a_wider_pipe_though_their_peak_is_lower_for_each(double people, double diameter, double peakFlow)
    {
        var pipe = SewerOf([StreetOf((0, 0), (100, 0))], [PeopleAt(100, 10, people)])!.Pipes[0];

        pipe.DiameterMillimetres.Should().Be(diameter);
        pipe.PeakFlowLitresPerSecond.Should().BeApproximately(peakFlow, 0.01);
    }

    [Fact]
    public void One_pipe_runs_from_junction_to_junction_and_takes_the_homes_along_it()
    {
        var sewer = SewerOf(
            [StreetOf((0, 0), (300, 0)), StreetOf((200, 0), (200, 90))], [PeopleAt(300, 10, 100), PeopleAt(250, 10, 50), PeopleAt(210, 90, 30), PeopleAt(100, 10, 20)])!;

        sewer.Pipes.Select(pipe => Math.Round(pipe.LengthMetres, 6)).Should().Equal(100, 90, 200);
        sewer.Pipes[^1].PeakFlowLitresPerSecond.Should().BeApproximately(200 * 130.4 / 86_400 * 5, 1e-9);
        sewer.Pipes[^1].StartDepthMetres.Should().BeApproximately(1.9, 1e-9);
        sewer.Manholes.Should().Be(5);
    }

    [Fact]
    public void A_pipe_never_gets_narrower_downstream()
    {
        var sewer = SewerOf(
            [StreetOf((0, 0), (200, 0)), StreetOf((100, 0), (100, 50))], [PeopleAt(200, 10, 5_000), PeopleAt(110, 50, 10)],
            point => point.X < 100 ? 3 * point.X / 100 : 3)!;

        sewer.Pipes.Select(pipe => pipe.DiameterMillimetres).Should().Equal(250, 200, 250);
    }

    [Fact]
    public void A_pipe_too_deep_at_its_end_needs_a_pump_and_the_next_one_starts_shallow_again()
    {
        var sewer = SewerOf(
            [StreetOf((0, 0), (1_100, 0)), StreetOf((100, 0), (100, 50))], [PeopleAt(1_100, 10, 100), PeopleAt(110, 50, 10)])!;

        sewer.Pipes[0].EndDepthMetres.Should().BeApproximately(6.4, 1e-9);
        sewer.Pipes[0].NeedsAPumpAtItsEnd.Should().BeTrue();
        sewer.Pipes[^1].StartDepthMetres.Should().BeApproximately(1.65, 1e-9);
    }

    [Fact]
    public void A_dip_in_the_ground_puts_the_whole_pipe_deeper_so_that_it_keeps_its_cover_there()
    {
        var pipe = SewerOf([StreetOf((0, 0), (100, 0))], [PeopleAt(100, 10, 100)], point => Math.Abs(point.X - 50) < 1 ? -2 : 0)!.Pipes[0];

        pipe.StartDepthMetres.Should().BeApproximately(3.15, 1e-9);
        pipe.EndDepthMetres.Should().BeApproximately(3.65, 1e-9);
    }

    [Fact]
    public void On_steep_ground_the_fall_stays_below_the_one_that_is_too_fast_and_the_end_keeps_its_cover()
    {
        var pipe = SewerOf([StreetOf((0, 0), (100, 0))], [PeopleAt(100, 10, 100)], point => point.X / 10)!.Pipes[0];

        pipe.GradientPercent.Should().BeApproximately(4.46, 0.01);
        pipe.EndDepthMetres.Should().BeApproximately(1.4, 1e-9);
    }

    [Fact]
    public void More_sewage_than_the_widest_pipe_carries_is_told()
    {
        SewerOf([StreetOf((0, 0), (100, 0))], [PeopleAt(100, 10, 100_000)])!.Pipes[0].CarriesItsPeakFlow.Should().BeFalse();
    }

    [Fact]
    public void Homes_without_a_street_to_the_end_point_are_not_joined()
    {
        SewerOf([StreetOf((0, 0), (100, 0)), StreetOf((0, 500), (100, 500))], [PeopleAt(50, 10, 10), PeopleAt(50, 510, 40, homes: 8), PeopleAt(50, 200, 5)])!
            .HomesNotJoined.Should().Be(9);
    }

    [Fact]
    public void Without_a_street_at_the_end_point_or_a_height_there_is_no_sewer()
    {
        SewerOf([StreetOf((200, 0), (300, 0))], [PeopleAt(250, 10, 10)]).Should().BeNull();
        SewerOf([StreetOf((0, 0), (100, 0))], [PeopleAt(100, 10, 10)], _ => null).Should().BeNull();
    }
}
