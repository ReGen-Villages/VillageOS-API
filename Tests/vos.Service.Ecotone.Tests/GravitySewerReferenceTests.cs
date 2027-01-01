using System.Text.Json;
using FluentAssertions;
using vos.Service.Ecotone.Checks;
using Xunit;

namespace vos.Service.Ecotone.Tests;

// The cases are written by tools/infrastructure-reference-cases/sewer_cases.py.
public class GravitySewerReferenceTests
{
    // One person sends one litre a second, so that the people are the flow.
    private static readonly SewerAssumptions Assumptions = new(86_400, 0.013, 1.2, 6, 2.5, 0.75, 100, 1, double.MaxValue, 1, 0, 40);

    [Fact]
    public void A_pipe_carries_what_EPA_SWMM_lets_through_at_the_same_filling()
    {
        foreach (var pipe in Read())
            foreach (var flow in pipe.Flows)
            {
                var size = new PipeSize(pipe.DiameterMillimetres, flow.GradientPercent);
                PipeFor(size, flow.LitresPerSecond * 0.99, fallOfTheGround: 0).CarriesItsPeakFlow.Should().BeTrue("{0} at {1} %", size, flow.GradientPercent);
                PipeFor(size, flow.LitresPerSecond * 1.01, fallOfTheGround: 0).CarriesItsPeakFlow.Should().BeFalse("{0} at {1} %", size, flow.GradientPercent);
            }
    }

    [Fact]
    public void On_steep_ground_a_pipe_falls_as_far_as_the_greatest_velocity_allows_in_EPA_SWMM()
    {
        foreach (var pipe in Read())
            PipeFor(new(pipe.DiameterMillimetres, 0.1), 1, fallOfTheGround: 0.5).GradientPercent
                .Should().BeApproximately(pipe.GreatestGradientPercent, pipe.GreatestGradientPercent * 0.02, "at {0} mm", pipe.DiameterMillimetres);
    }

    private static SewerPipe PipeFor(PipeSize size, double litresPerSecond, double fallOfTheGround) =>
        GravitySewer.Of(
            [new([new(0, 0), new(100, 0)], 8)], [new(new(100, 0), 1, litresPerSecond)], new(0, 0), point => point.X * fallOfTheGround, [size], Assumptions)!
            .Pipes.Should().ContainSingle().Subject;

    private static Pipe[] Read() => JsonSerializer.Deserialize<Cases>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceCases", "pipes.json")), JsonSerializerOptions.Web)!.Pipes;

    private sealed record Cases(Pipe[] Pipes);

    private sealed record Flow(double GradientPercent, double LitresPerSecond);

    private sealed record Pipe(double DiameterMillimetres, double GreatestGradientPercent, Flow[] Flows);
}
