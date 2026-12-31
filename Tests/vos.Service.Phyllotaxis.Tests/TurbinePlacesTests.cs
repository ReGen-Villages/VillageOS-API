using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class TurbinePlacesTests
{
    private static readonly TurbineAssumptions Assumptions = DemoAssumptions.Turbine;
    private static readonly DrawnGround NothingDrawn = new([], 0, [], 0, []);
    private static readonly Border FarBorder = new([new(-1_000, -1_000), new(3_000, -1_000), new(3_000, 1_000), new(-1_000, 1_000)]);

    // A ridge 41 cells of 30 m long and 3 wide, highest at column 10 of the middle row.
    private static TerrainGrid Ridge(Func<int, int, double>? slope = null, Func<int, int, Ground>? ground = null) =>
        Grids.Build(41, 3, 30, (column, row) => 100 - 0.1 * Math.Abs(column - 10) - 0.01 * Math.Abs(row - 1), slope ?? ((_, _) => 5), ground: ground);

    [Theory]
    [InlineData(116, 464)]
    [InlineData(126, 504)]
    [InlineData(48, 200)]
    public void Turbines_stand_four_rotor_diameters_apart_and_never_nearer_than_two_hundred_metres(double rotorMetres, double spacingMetres)
    {
        TurbinePlaces.SpacingMetres(rotorMetres, Assumptions).Should().Be(spacingMetres);
    }

    [Fact]
    public void The_highest_ground_comes_first_and_the_next_place_is_the_highest_a_full_spacing_away()
    {
        var places = TurbinePlaces.Pick(Ridge(), FarBorder, 464, [], NothingDrawn, Assumptions);

        places.Select(place => place.Cell).Should().Equal(new Cell(10, 1), new Cell(26, 1));
        places[1].HeightMetres.Should().BeApproximately(98.4, 1e-9);
        places[1].Centre.Should().Be(new Point(780, 30));
    }

    [Fact]
    public void A_place_nearer_to_the_edge_of_the_parcel_than_its_distance_is_passed_over()
    {
        var border = new Border([new(-1_000, -1_000), new(500, -1_000), new(500, 1_000), new(-1_000, 1_000)]);

        var places = TurbinePlaces.Pick(Ridge(), border, 464, [], NothingDrawn, Assumptions with { ClearOfParcelEdgeMetres = 222 });

        places.Select(place => place.Cell).Should().Equal(new Cell(9, 1));
    }

    [Fact]
    public void A_summit_as_steep_as_fifteen_per_cent_is_passed_over()
    {
        var places = TurbinePlaces.Pick(Ridge(slope: (column, _) => column == 10 ? 15 : 5), FarBorder, 464, [], NothingDrawn, Assumptions);

        places.Select(place => place.Cell).Should().Equal(new Cell(9, 1), new Cell(25, 1));
    }

    [Fact]
    public void Ground_kept_clear_carries_no_turbine()
    {
        var places = TurbinePlaces.Pick(Ridge(ground: (column, _) => column == 10 ? Ground.Floods : Ground.Buildable), FarBorder, 464, [], NothingDrawn, Assumptions);

        places.Select(place => place.Cell).Should().Equal(new Cell(9, 1), new Cell(25, 1));
    }

    [Fact]
    public void A_place_inside_a_circle_kept_clear_is_passed_over()
    {
        var places = TurbinePlaces.Pick(Ridge(), FarBorder, 464, [new KeepClear(new Point(300, 30), 100)], NothingDrawn, Assumptions);

        places.Select(place => place.Cell).Should().Equal(new Cell(6, 1), new Cell(22, 1), new Cell(38, 1));
    }

    // The cell at column 6 is 120 m from the middle of the plot and 110 m from its edge.
    [Fact]
    public void A_place_nearer_to_the_edge_of_a_homes_plot_than_its_distance_is_passed_over()
    {
        var plot = new GroundRectangle(new Point(300, 30), WidthMetres: 10, DepthMetres: 20, BearingDegrees: 0);

        var places = TurbinePlaces.Pick(
            Ridge(), FarBorder, 464, [], new DrawnGround([plot], FromHomesMetres: 115, [], FromWorkplacesMetres: 0, [plot]), Assumptions);

        places.Select(place => place.Cell).Should().Equal(new Cell(5, 1), new Cell(21, 1), new Cell(37, 1));
    }

    [Fact]
    public void A_place_nearer_to_the_edge_of_a_workplaces_plot_than_its_own_distance_is_passed_over()
    {
        var plot = new GroundRectangle(new Point(300, 30), WidthMetres: 10, DepthMetres: 20, BearingDegrees: 0);

        var places = TurbinePlaces.Pick(
            Ridge(), FarBorder, 464, [], new DrawnGround([], FromHomesMetres: 500, [plot], FromWorkplacesMetres: 115, [plot]), Assumptions);

        places.Select(place => place.Cell).Should().Equal(new Cell(5, 1), new Cell(21, 1), new Cell(37, 1));
    }

    // The plot reaches from 265 to 335 m east, over the cells at 270, 300 and 330 m.
    [Fact]
    public void A_place_in_a_plot_or_a_street_is_passed_over_and_one_beside_it_is_not()
    {
        var plot = new GroundRectangle(new Point(300, 30), WidthMetres: 10, DepthMetres: 70, BearingDegrees: 0);

        var places = TurbinePlaces.Pick(
            Ridge(), FarBorder, 464, [], new DrawnGround([], FromHomesMetres: 115, [plot], FromWorkplacesMetres: 0, [plot]), Assumptions);

        places[0].Cell.Should().Be(new Cell(10, 0));
    }

    [Fact]
    public void The_village_and_each_reservoir_are_kept_clear_by_their_radius_and_the_clearance()
    {
        var grid = Ridge();
        var reservoir = new ReservoirPlace(new Point(605, 35), 20, new Cell(20, 1), 99, 2, 4);

        var keepClear = TurbinePlaces.AroundVillageAndReservoirs(grid, new Cell(10, 1), 144, [reservoir], DemoAssumptions.Clearance);

        keepClear.Should().Equal(new KeepClear(new Point(300, 30), 204), new KeepClear(new Point(600, 30), 80));
    }

    [Fact]
    public void Without_a_village_only_the_reservoirs_are_kept_clear()
    {
        TurbinePlaces.AroundVillageAndReservoirs(Ridge(), null, 144, [], DemoAssumptions.Clearance).Should().BeEmpty();
    }
}
