using System.Text.Json;
using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using vos.Service.Phyllotaxis.Services;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// A hotel fills the middle block, homes stand in the next one, and sport lies beside the village.
public class DrawnThingsTests
{
    private static readonly Point Middle = new(510, 510);
    private static readonly LocalFrame Frame = new(new Position(47, 8), 111_000, 76_000);
    private static readonly VillageElement Townhomes = new(Guid.NewGuid(), "townhomes");
    private static readonly VillageElement Apartments = new(Guid.NewGuid(), "apartments");
    private static readonly VillageElement Hotel = new(Guid.NewGuid(), "hotel");
    private static readonly VillageElement Sport = new(Guid.NewGuid(), "sport");

    private static readonly DrawnVillage Village = VillageLayout.Draw(
        new VillageGround(StreetFrame.Straight(Middle, 0), Grids.Rectangle(10, 10, 1010, 1010), Grids.Build(35, 35, 30, (_, _) => 0)),
        new VillageWanted(
            [new("apartments", 40, 1200, HomesOnAPlot: 30), new("townhomes", 5, 200, HomesOnAPlot: 1)],
            [new("hotel", 10_000, VillageZone.InTheCore, null)],
            [new(new("sport", 5000, VillageZone.OutsideTheCore, null), null)],
            Neighbourhoods: 1, Entrances: []),
        DemoAssumptions.Layout with { LongestBlockSideMetres = 100 });

    private static readonly IReadOnlyList<DrawnThing> Things = DrawnThings.Of(
        Village, Frame, new Dictionary<string, VillageElement>
        {
            ["apartments"] = Apartments, ["townhomes"] = Townhomes, ["hotel"] = Hotel, ["sport"] = Sport,
        });

    private static List<DrawnThing> OfKind(Role kind) => [.. Things.Where(thing => thing.Kind == kind)];

    private static double Number(DrawnThing thing, string property) => Convert.ToDouble(thing.Values[property].Value);

    private static JsonElement Geometry(DrawnThing thing, string property)
    {
        thing.Values[property].TypeInfo.Should().Be("vos.GeoJson");
        return JsonSerializer.SerializeToElement(thing.Values[property].Value);
    }

    private static Point At(JsonElement position)
    {
        var point = Frame.At(new Position(position[1].GetDouble(), position[0].GetDouble()));
        return new Point(point.X, point.Y);
    }

    [Fact]
    public void Everything_drawn_becomes_one_thing_and_no_two_share_kind_element_and_number()
    {
        OfKind(PhyllotaxisRoles.VillageBlock).Should().HaveCount(Village.Blocks.Count);
        OfKind(PhyllotaxisRoles.VillageStreet).Should().HaveCount(Village.Streets.Count);
        OfKind(PhyllotaxisRoles.HomePlot).Should().HaveCount(Village.Homes.Count);
        OfKind(PhyllotaxisRoles.ServicePlot).Should().HaveCount(Village.Services.Count);
        Things.Select(thing => (thing.Kind, thing.PlotFor, thing.Number)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Homes_are_numbered_for_each_element_so_more_homes_of_one_kind_leave_the_others_their_numbers()
    {
        var homes = OfKind(PhyllotaxisRoles.HomePlot);

        homes.Where(home => home.PlotFor == Apartments).Select(home => home.Number).Should().Equal(1, 2);
        homes.Where(home => home.PlotFor == Townhomes).Select(home => home.Number).Should().Equal(1, 2, 3, 4, 5);
        homes.Where(home => home.PlotFor == Apartments).Select(home => home.Values["homes"].Value).Should().Equal(30L, 10L);
    }

    [Fact]
    public void A_plot_states_its_middle_its_sides_and_its_direction()
    {
        var hotel = OfKind(PhyllotaxisRoles.ServicePlot).Single(plot => plot.PlotFor == Hotel);

        var middle = Frame.At(new Position(Number(hotel, "latitude"), Number(hotel, "longitude")));
        new Point(middle.X, middle.Y).DistanceTo(Middle).Should().BeLessThan(1e-6);
        Number(hotel, "widthMetres").Should().BeApproximately(100, 1e-6);
        Number(hotel, "depthMetres").Should().BeApproximately(100, 1e-6);
        Number(hotel, "bearingDegrees").Should().BeApproximately(0, 1e-6);
    }

    [Fact]
    public void A_plot_names_its_block_and_land_beside_the_village_names_none()
    {
        var blocks = OfKind(PhyllotaxisRoles.VillageBlock).Select(block => block.Number).ToList();

        OfKind(PhyllotaxisRoles.ServicePlot).Single(plot => plot.PlotFor == Hotel).StandsInBlock.Should().Be(1);
        OfKind(PhyllotaxisRoles.ServicePlot).Single(plot => plot.PlotFor == Sport).StandsInBlock.Should().BeNull();
        OfKind(PhyllotaxisRoles.HomePlot).Should().OnlyContain(home => home.StandsInBlock > 1 && blocks.Contains(home.StandsInBlock.Value));
    }

    [Fact]
    public void A_block_states_a_closed_border_its_land_and_its_neighbourhood()
    {
        var middle = OfKind(PhyllotaxisRoles.VillageBlock)[0];

        var boundary = Geometry(middle, "boundary");
        boundary.GetProperty("type").GetString().Should().Be("Polygon");
        var ring = boundary.GetProperty("coordinates")[0].EnumerateArray().Select(At).ToList();
        ring[^1].DistanceTo(ring[0]).Should().BeLessThan(1e-6);
        ring.Should().Contain(corner => corner.DistanceTo(new Point(460, 460)) < 1e-6);
        Number(middle, "landSquareMetres").Should().BeApproximately(10_000, 1e-3);
        middle.Values["neighbourhoodNumber"].Value.Should().Be(1L);
    }

    [Fact]
    public void A_street_states_its_line_its_width_its_length_and_its_land()
    {
        var streets = OfKind(PhyllotaxisRoles.VillageStreet);

        for (var index = 0; index < streets.Count; index++)
        {
            var line = Geometry(streets[index], "line");
            line.GetProperty("type").GetString().Should().Be("LineString");
            At(line.GetProperty("coordinates")[0]).DistanceTo(Village.Streets[index].Line[0]).Should().BeLessThan(1e-6);
            Number(streets[index], "widthMetres").Should().Be(Village.Streets[index].WidthMetres);
            Number(streets[index], "lengthMetres").Should().Be(Village.Streets[index].LengthMetres);
            Number(streets[index], "landSquareMetres").Should().Be(Village.Streets[index].LandSquareMetres);
        }
    }
}
