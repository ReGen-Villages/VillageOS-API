using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Shared.Tests.Geometry;

public class StormWaterTests
{
    private const string FlowingWater = "runoffClassOneInHundredBuiltOverGrid";
    private const string StandingWater = "standingWaterOneInHundredBuiltOverGrid";

    private static readonly StoredGrid Heights = GridOf(0, 1, 2);

    [Fact]
    public void A_grid_the_site_does_not_hold_covers_nothing_and_leaves_no_gap()
    {
        var storm = Storm();

        (storm.KnowsWhereWaterFlows, storm.KnowsWhereWaterStands).Should().Be((false, false));
        storm.Covers(0).Should().BeFalse();
        storm.HasNoGapAt(0).Should().BeTrue();
    }

    [Theory]
    [InlineData(FlowingWater)]
    [InlineData(StandingWater)]
    public void A_cell_without_a_value_in_a_grid_the_site_holds_is_a_gap(string property)
    {
        var storm = Storm((property, GridOf(0, double.NaN, 0)));

        Enumerable.Range(0, 3).Select(storm.HasNoGapAt).Should().Equal(true, false, true);
    }

    private static StoredGrid GridOf(params double[] values) => new(47, 8, 10, 0.00009, 0.00013, 1, values.Length, values);

    private static StormWater Storm(params (string Property, StoredGrid Grid)[] held) => new(
        new SnapshotThing(
            Guid.NewGuid(), "Willow Bend", false,
            held.ToDictionary(one => one.Property, one => new SnapshotProperty(JsonSerializer.SerializeToElement(one.Grid.Written()), null, null)), null, [], null),
        Heights, new HashSet<double> { 2 }, 0.3);
}
