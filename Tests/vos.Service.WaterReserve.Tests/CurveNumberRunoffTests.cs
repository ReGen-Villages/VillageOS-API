using FluentAssertions;
using vos.Service.WaterReserve.Services;
using Xunit;

namespace vos.Service.WaterReserve.Tests;

public class CurveNumberRunoffTests
{
    private const double MillimetresPerInch = 25.4;

    // Table 2-1 of TR-55 states the runoff depth in inches, to two decimals.
    [Theory]
    [InlineData(1.0, 80, 0.08)]
    [InlineData(1.0, 85, 0.17)]
    [InlineData(2.0, 75, 0.38)]
    [InlineData(2.0, 85, 0.80)]
    [InlineData(4.0, 80, 2.04)]
    [InlineData(4.0, 90, 2.92)]
    public void The_runoff_is_that_of_the_published_table(double rainInches, double curveNumber, double runoffInches)
    {
        var runoff = CurveNumberRunoff.Millimetres(rainInches * MillimetresPerInch, curveNumber) / MillimetresPerInch;

        runoff.Should().BeApproximately(runoffInches, 0.005);
    }

    [Fact]
    public void Rain_the_ground_takes_up_before_any_runs_off_gives_none() =>
        CurveNumberRunoff.Millimetres(8.9, 85).Should().Be(0);
}
