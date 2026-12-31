using System.Text.Json;
using FluentAssertions;
using vos.Service.EnergyBalance.Services;
using Xunit;

namespace vos.Service.EnergyBalance.Tests;

// The cases are written by tools/energy-reference-cases/panel_cases.py.
public class PanelReferenceTests
{
    private static readonly SkyAssumptions Sky = new(DirectNormalCapWattsPerSquareMetre: 1400, LowestSunCosine: 0.1, GroundReflectance: 0.3);

    [Fact]
    public void The_radiation_on_a_panel_agrees_with_the_System_Advisor_Model_in_each_hour_and_over_the_days()
    {
        var cases = JsonSerializer.Deserialize<ReferenceCase[]>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceCases", "panels.json")), JsonSerializerOptions.Web)!;
        cases.Should().NotBeEmpty();

        foreach (var reference in cases)
            OnPanel(reference).Should().BeApproximately(reference.PanelWatts, 20, "at {0} and latitude {1}", reference.MiddleOfTheHour, reference.LatitudeDegrees);

        foreach (var panel in cases.GroupBy(reference => (reference.LatitudeDegrees, reference.TiltDegrees)))
            (panel.Sum(OnPanel) / panel.Sum(reference => reference.PanelWatts)).Should().BeApproximately(1, 0.01, "at {0}", panel.Key);
    }

    private static double OnPanel(ReferenceCase reference) => PanelRadiation.WattsPerSquareMetre(
        reference.GlobalWatts, reference.DirectWatts,
        SunPosition.At(reference.MiddleOfTheHour.UtcDateTime, reference.LatitudeDegrees, reference.LongitudeDegrees),
        reference.TiltDegrees, reference.LatitudeDegrees, Sky);

    private sealed record ReferenceCase(
        DateTimeOffset MiddleOfTheHour, double LatitudeDegrees, double LongitudeDegrees, double TiltDegrees,
        double GlobalWatts, double DirectWatts, double PanelWatts);
}
