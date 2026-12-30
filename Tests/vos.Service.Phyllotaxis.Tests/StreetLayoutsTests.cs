using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// Ground that rises 10 % towards a bearing of 120 degrees, so its contours run at 30. The first entrance lies due east of the village.
public class StreetLayoutsTests
{
    private const double VillageRadiusMetres = 300;

    private static readonly Point Middle = new(1500, 1500);
    private static readonly Border Site = Grids.Rectangle(10, 510, 2990, 2490);

    private static double Height(double east, double north) =>
        0.1 * (east * Math.Sin(double.DegreesToRadians(120)) + north * Math.Cos(double.DegreesToRadians(120)));

    private static TerrainGrid Grid(Func<double, double, double>? height = null) =>
        Grids.Build(101, 101, 30, (column, row) => (height ?? Height)(column * 30, row * 30));

    private static VillageStreetFrame FrameFor(StreetLayout layout, double meanSlopePercent = 10, TerrainGrid? grid = null) =>
        StreetLayouts.FrameFor(
            layout, new VillageSite(grid ?? Grid(), Site, Middle, VillageRadiusMetres, meanSlopePercent, new Point(2990, 1500), WindFromDegrees: 45),
            new StreetLayoutAssumptions(FollowsContoursFromSlopePercent: 5, ReachMetres: 1000, DemoAssumptions.ContourStreet));

    [Fact]
    public void The_contours_are_found_from_the_ground_under_the_village_alone()
    {
        var elsewhereRisingNorth = Grid((east, north) => Middle.DistanceTo(new(east, north)) <= VillageRadiusMetres ? Height(east, north) : 0.3 * north);

        StreetDirection.AlongTheContours(elsewhereRisingNorth,Middle, VillageRadiusMetres).Should().BeApproximately(30, 1e-6);
    }

    [Fact]
    public void Cells_whose_height_is_not_known_are_left_out()
    {
        var withAGap = Grid((east, north) => east is > 1400 and < 1600 ? double.NaN : Height(east, north));

        StreetDirection.AlongTheContours(withAGap, Middle, VillageRadiusMetres).Should().BeApproximately(30, 1e-6);
    }

    [Fact]
    public void Level_ground_and_ground_of_unknown_height_have_no_contours_to_follow()
    {
        StreetDirection.AlongTheContours(Grid((_, _) => 420), Middle, VillageRadiusMetres).Should().BeNull();
        StreetDirection.AlongTheContours(Grid((_, _) => double.NaN), Middle, VillageRadiusMetres).Should().BeNull();
    }

    [Fact]
    public void Organic_streets_on_steep_ground_turn_along_the_contours_and_run_level()
    {
        var rolling = Grid((east, north) => Height(east, north) + 2 * Math.Sin(north / 200));

        var (frame, tooFlatToFollow) = FrameFor(StreetLayout.Organic, grid: rolling);

        tooFlatToFollow.Should().BeFalse();
        frame.BearingBeforeTheBendDegrees.Should().BeInRange(20, 40);
        double ClimbAlong(StreetFrame streets) =>
            rolling.HeightAt(streets.ToGround(new(200, 0))) - rolling.HeightAt(streets.ToGround(new(-200, 0)));
        Math.Abs(ClimbAlong(frame)).Should().BeLessThan(Math.Abs(ClimbAlong(StreetFrame.Straight(Middle, frame.BearingBeforeTheBendDegrees))));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Organic_streets_stay_straight_and_run_towards_the_entrance_up_to_the_slope_from_which_they_follow_the_ground(double meanSlopePercent)
    {
        var (frame, tooFlatToFollow) = FrameFor(StreetLayout.Organic, meanSlopePercent);

        tooFlatToFollow.Should().BeTrue();
        ShouldBeStraight(frame, 90);
    }

    [Fact]
    public void A_grid_of_blocks_stays_straight_and_runs_towards_the_entrance_on_steep_ground_too()
    {
        var (frame, tooFlatToFollow) = FrameFor(StreetLayout.GridOfBlocks);

        tooFlatToFollow.Should().BeFalse();
        ShouldBeStraight(frame, 90);
    }

    [Fact]
    public void Streets_along_the_site_border_run_with_its_long_side_whatever_the_entrance()
    {
        var site = new VillageSite(Grid(), Grids.Rectangle(510, 10, 2490, 2990), Middle, VillageRadiusMetres, 10, new Point(2490, 1500), 45);

        var (frame, tooFlatToFollow) = StreetLayouts.FrameFor(
            StreetLayout.AlongTheSiteBorder, site, new StreetLayoutAssumptions(5, 1000, DemoAssumptions.ContourStreet));

        tooFlatToFollow.Should().BeFalse();
        ShouldBeStraight(frame, 0);
    }

    private static void ShouldBeStraight(StreetFrame frame, double bearingDegrees)
    {
        frame.BearingBeforeTheBendDegrees.Should().BeApproximately(bearingDegrees, 1e-9);
        foreach (var point in new StreetPoint[] { new(400, 0), new(-250, 300) })
            frame.ToGround(point).DistanceTo(StreetFrame.Straight(Middle, bearingDegrees).ToGround(point)).Should().BeLessThan(1e-6);
    }
}
