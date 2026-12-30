using System.Text.Json;
using FluentAssertions;
using vos.Service.Shared.Geometry;
using Xunit;

namespace vos.Service.Shared.Tests.Geometry;

public class GridFrameTests
{
    private static readonly StoredGrid Grid = new(
        OriginLatitude: 40, OriginLongitude: -30, CellSizeMetres: 50, LatitudeStepDegrees: 0.0004, LongitudeStepDegrees: 0.0006,
        Rows: 2, Columns: 3, Values: [1, 2, 3, 4, double.NaN, 6.1]);

    [Fact]
    public void A_grids_cell_centre_lies_a_whole_number_of_cells_from_the_south_west_one()
    {
        var point = LocalFrame.Of(Grid).At(new Position(40 + 3 * 0.0004, -30 + 2 * 0.0006));

        point.X.Should().BeApproximately(100, 1e-6);
        point.Y.Should().BeApproximately(150, 1e-6);
    }

    [Fact]
    public void A_point_goes_back_to_the_position_it_came_from()
    {
        var frame = LocalFrame.Of(Grid);
        var position = new Position(40.0123, -29.9876);

        var back = frame.PositionOf(frame.At(position));

        back.Latitude.Should().BeApproximately(position.Latitude, 1e-12);
        back.Longitude.Should().BeApproximately(position.Longitude, 1e-12);
    }

    [Fact]
    public void A_line_is_as_far_from_a_point_as_its_nearest_segment()
    {
        var line = new PlaneLine([new PlanePoint(0, 0), new PlanePoint(100, 0), new PlanePoint(100, 100)]);

        line.DistanceMetres(new PlanePoint(50, 30)).Should().BeApproximately(30, 1e-9);
        line.DistanceMetres(new PlanePoint(103, 104)).Should().BeApproximately(5, 1e-9);
    }

    [Fact]
    public void A_point_in_a_shapes_hole_is_not_in_the_shape()
    {
        PlanePoint[] Box(double from, double to) => [new(from, from), new(to, from), new(to, to), new(from, to)];
        var shape = new PlaneShape([new PlanePolygon(Box(0, 100), [Box(40, 60)])]);

        shape.Encloses(new PlanePoint(20, 20)).Should().BeTrue();
        shape.Encloses(new PlanePoint(50, 50)).Should().BeFalse();
        shape.Encloses(new PlanePoint(120, 50)).Should().BeFalse();
    }

    [Fact]
    public void A_grid_is_written_at_the_precision_the_model_holds_with_an_unknown_value_empty()
    {
        var written = JsonSerializer.SerializeToElement(Grid.Written());

        written.GetProperty("rows").GetInt32().Should().Be(2);
        written.GetProperty("columns").GetInt32().Should().Be(3);
        written.GetProperty("values")[4].ValueKind.Should().Be(JsonValueKind.Null);
        written.GetProperty("values")[5].GetDouble().Should().Be((float)6.1);
    }

    [Fact]
    public void Grids_are_laid_out_alike_whatever_values_they_hold_and_not_when_one_lies_elsewhere()
    {
        Grid.LaidOutAs(Grid with { Values = [] }).Should().BeTrue();
        Grid.LaidOutAs(Grid with { OriginLatitude = 40.0004 }).Should().BeFalse();
        (Grid with { Values = [1, 2] }).LaidOutAs(Grid).Should().BeFalse();
    }
}
