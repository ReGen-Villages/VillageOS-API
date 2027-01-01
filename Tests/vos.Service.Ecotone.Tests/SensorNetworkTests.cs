using FluentAssertions;
using vos.Service.Ecotone.Checks;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Ecotone.Tests;

public class SensorNetworkTests
{
    private static readonly PlanePoint Middle = new(0, 0);
    private static readonly Street[] Streets = [new([new(-1_000, 0), new(1_000, 0)], 8)];

    private static SensorPlace SensorAt(double x, double y) => new(SensorKind.SoilMoistureSensor, new(x, y));

    private static SensorNetwork NetworkOf(IReadOnlyList<PlanePoint> buildings, params SensorPlace[] places) =>
        SensorNetwork.Of(places, buildings, Streets, Middle, 600);

    [Fact]
    public void The_building_that_reaches_most_devices_carries_the_gateway()
    {
        var network = NetworkOf([new(900, 10), new(100, 10)], SensorAt(0, 0), SensorAt(300, 0), SensorAt(600, 0));

        network.Gateways.Should().Equal(new SensorGateway(new(100, 10), false, true));
        network.Devices.Should().OnlyContain(device => device.Gateway == 0);
    }

    [Fact]
    public void Devices_out_of_reach_of_every_building_share_one_mast()
    {
        var network = NetworkOf([new(0, 10)], SensorAt(0, 0), SensorAt(-900, 700), SensorAt(-900, 1_200), SensorAt(-900, 1_700));

        network.Gateways.Should().Equal(new SensorGateway(new(0, 10), false, true), new SensorGateway(new(-900, 1_200), true, true));
        network.Devices.Select(device => device.Gateway).Should().Equal(0, 1, 1, 1);
    }

    [Fact]
    public void Gateways_share_the_cable_where_their_ways_to_the_middle_meet()
    {
        NetworkOf([new(300, 10), new(900, 20)], SensorAt(-200, 0), SensorAt(1_400, 0)).CableMetres.Should().BeApproximately(900 + 10 + 20, 1e-6);
    }

    [Fact]
    public void A_gateway_on_a_street_that_does_not_lead_to_the_middle_is_not_joined()
    {
        var network = SensorNetwork.Of([SensorAt(0, 2_000)], [], [.. Streets, new([new(-50, 2_000), new(50, 2_000)], 8)], Middle, 600);

        network.Gateways[0].IsJoinedAlongTheStreets.Should().BeFalse();
        (network.DevicesWithoutAJoinedGateway, network.CableMetres).Should().Be((1, 0));
    }

    [Fact]
    public void Without_devices_there_is_no_gateway_and_no_cable()
    {
        var network = NetworkOf([new(0, 10)]);

        network.Gateways.Should().BeEmpty();
        network.CableMetres.Should().Be(0);
    }

    [Fact]
    public void Stations_along_the_streets_keep_their_spacing()
    {
        SensorPlaces.AlongTheStreets(Streets, Middle, 400).Select(place => place.X).Should().BeEquivalentTo([0d, 400, -400, 800, -800]);
    }

    [Fact]
    public void Places_are_spread_over_the_free_ground_round_the_village()
    {
        var places = SensorPlaces.SpreadOver(new(Middle, 100, 500), 50, point => point.X > 0);

        places.Should().HaveCount(50).And.OnlyContain(point => point.X > 0);
        places.Select(point => StreetLine.Distance(point, Middle)).Should().OnlyContain(metres => metres >= 100 && metres <= 500);
    }

    [Fact]
    public void Too_little_free_ground_gives_fewer_places()
    {
        SensorPlaces.SpreadOver(new(Middle, 100, 500), 50, _ => false).Should().BeEmpty();
    }
}
