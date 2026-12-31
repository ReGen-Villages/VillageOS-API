using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class VillageLayoutTests
{
    private static readonly Point Middle = new(510, 510);
    private static readonly ServiceWanted Hotel = new("hotel", 10_000, VillageZone.InTheCore, null);

    private static VillageGround Site(double halfSideMetres = 500) => new(
        StreetFrame.Straight(Middle, 0),
        Grids.Rectangle(Middle.East - halfSideMetres, Middle.North - halfSideMetres, Middle.East + halfSideMetres, Middle.North + halfSideMetres),
        Grids.Build(35, 35, 30, (_, _) => 0));

    private static VillageWanted Wanted(int homes, params ServiceWanted[] services) =>
        new([new HomesWanted("townhomes", homes, 200, HomesOnAPlot: 1)], services, [], Neighbourhoods: 1, Entrances: []);

    private static DrawnVillage Draw(VillageWanted wanted, double longestSideMetres = 150, VillageGround? site = null) =>
        VillageLayout.Draw(site ?? Site(), wanted, DemoAssumptions.Layout with { LongestBlockSideMetres = longestSideMetres });

    [Fact]
    public void The_smallest_side_is_kept_when_it_holds_the_village_on_the_least_land()
    {
        var village = Draw(Wanted(4));

        village.BlockSideMetres.Should().Be(100);
        village.Blocks.Should().ContainSingle();
        village.HomesMissing.Should().BeEmpty();
    }

    // Alone the hotel fills one block of 110 m. With homes 20 m deep beside it, one block of 130 m takes less land than two of 110 m,
    // and one of 120 m leaves them only 19 m.
    [Theory]
    [InlineData(0, 110)]
    [InlineData(4, 130)]
    public void A_service_larger_than_the_smallest_block_makes_the_blocks_as_large_as_the_village_needs(int homes, double sideMetres)
    {
        var village = Draw(Wanted(homes, Hotel with { SquareMetres = 12_100 }));

        village.BlockSideMetres.Should().Be(sideMetres);
        village.Blocks.Should().ContainSingle();
        village.ServicesNotPlaced.Should().BeEmpty();
        village.HomesMissing.Should().BeEmpty();
    }

    // The hotel fills the middle block, and a block of its own holds at most 40 of these homes.
    [Fact]
    public void No_more_blocks_are_taken_than_the_village_needs()
    {
        Draw(Wanted(40, Hotel), longestSideMetres: 100).Blocks.Should().HaveCount(2);
        Draw(Wanted(60, Hotel), longestSideMetres: 100).Blocks.Should().HaveCount(3);
    }

    // The land of the hotel and 45 homes is 1.9 ha, but beside the hotel's block one more holds only 40 of them.
    [Fact]
    public void A_block_is_added_when_the_land_is_enough_but_the_homes_do_not_fit()
    {
        var village = Draw(Wanted(45, Hotel), longestSideMetres: 100);

        village.Blocks.Should().HaveCount(3);
        village.HomesMissing.Should().BeEmpty();
    }

    [Fact]
    public void No_blocks_are_taken_for_a_service_that_fits_in_none()
    {
        var tooLarge = Hotel with { SquareMetres = 20_000 };

        var village = Draw(Wanted(4, tooLarge), longestSideMetres: 100);

        village.Blocks.Should().ContainSingle();
        village.ServicesNotPlaced.Should().Equal(tooLarge);
    }

    [Fact]
    public void A_village_the_site_cannot_hold_is_drawn_as_far_as_it_fits()
    {
        var village = Draw(Wanted(1000), site: Site(halfSideMetres: 65));

        village.Homes.Should().NotBeEmpty();
        (village.HomesMissing.Single().Homes + village.Homes.Sum(home => home.Homes)).Should().Be(1000);
    }

    [Fact]
    public void A_village_goes_round_a_reservoir_with_its_homes_services_and_streets()
    {
        var reservoir = new KeepClear(new Point(640, 510), 60);
        IEnumerable<GroundRectangle> GroundOf(DrawnVillage drawn) => PlotsOf(drawn).Concat(drawn.Streets.SelectMany(street => street.Pieces));

        var village = Draw(Wanted(200, Hotel), site: Site() with { Reservoirs = [reservoir] });

        GroundOf(Draw(Wanted(200, Hotel))).Min(piece => piece.DistanceTo(reservoir.Centre)).Should().Be(0);
        GroundOf(village).Min(piece => piece.DistanceTo(reservoir.Centre)).Should().BeGreaterThanOrEqualTo(60);
        village.HomesMissing.Should().BeEmpty();
        village.ServicesNotPlaced.Should().BeEmpty();
    }

    [Fact]
    public void Homes_that_find_no_place_beside_a_reservoir_are_counted()
    {
        var village = Draw(Wanted(300), site: Site(halfSideMetres: 170) with { Reservoirs = [new KeepClear(new Point(640, 510), 60)] });

        Draw(Wanted(300), site: Site(halfSideMetres: 170)).HomesMissing.Should().BeEmpty();
        (village.HomesMissing.Single().Homes + village.Homes.Sum(home => home.Homes)).Should().Be(300);
    }

    [Fact]
    public void Streets_between_blocks_are_wide_only_when_there_are_several_neighbourhoods()
    {
        Draw(Wanted(100)).Streets.Should().OnlyContain(street => street.WidthMetres <= 10);
        Draw(Wanted(100) with { Neighbourhoods = 2 }).Streets.Should().Contain(street => street.WidthMetres == 15);
    }

    [Fact]
    public void An_entrance_gets_a_street_and_without_one_no_street_leaves_the_village()
    {
        var without = Draw(Wanted(4));
        var with = Draw(Wanted(4) with { Entrances = [new Point(455, 20)] });

        with.Streets.Should().HaveCount(without.Streets.Count + 1);
        with.Streets.Should().ContainSingle(street => street.Line[0] == new Point(455, 20)).Which.Line[^1].Should().Be(new Point(455, 450));
        with.EntrancesNotJoined.Should().BeEmpty();
    }

    // The entrance lies on a strip of land joined to the rest of the site by a neck narrower than one cell of the terrain.
    [Fact]
    public void An_entrance_without_a_way_to_the_village_is_told_and_gets_no_street()
    {
        var border = new Border([new(10, 10), new(1010, 10), new(1010, 140), new(920, 140), new(920, 200), new(1010, 200), new(1010, 1010), new(10, 1010), new(10, 200), new(910, 200), new(910, 140), new(10, 140)]);
        var site = new VillageGround(
            StreetFrame.Straight(Middle, 0), border, Grids.Build(35, 35, 30, (_, _) => 0, inside: (column, row) => border.Holds(new Point(column * 30, row * 30))));
        var entrance = new Point(455, 20);

        var village = Draw(Wanted(4) with { Entrances = [entrance] }, site: site);

        village.EntrancesNotJoined.Should().Equal(entrance);
        village.Streets.Should().HaveCount(Draw(Wanted(4), site: site).Streets.Count);
        village.HomesMissing.Should().BeEmpty();
    }

    // The site is one block wide, and the ground beside the middle block floods on both sides.
    [Fact]
    public void A_block_apart_holds_its_homes_and_is_joined_by_a_street()
    {
        var border = Grids.Rectangle(10, 446, 1010, 574);
        var site = new VillageGround(
            StreetFrame.Straight(Middle, 0), border,
            Grids.Build(35, 35, 30, (_, _) => 0,
                ground: (column, _) => column is >= 12 and <= 14 or >= 20 and <= 22 ? Ground.Floods : Ground.Buildable,
                inside: (column, row) => border.Holds(new Point(column * 30, row * 30))));

        var village = Draw(Wanted(20, Hotel), longestSideMetres: 100, site);

        village.Blocks.Select(block => block.Slot).Should().Equal(BlockSlot.Middle, new BlockSlot(0, -2));
        village.HomesMissing.Should().BeEmpty();
        village.Homes.Should().OnlyContain(home => home.Block == new BlockSlot(0, -2));
        village.Streets.Should().ContainSingle(street => street.Line[0] == new Point(460, 510)).Which.Line[^1].Should().Be(new Point(340, 510));
        village.BlocksNotJoined.Should().BeEmpty();
        PlotOverlaps.Count(PlotsOf(village)).Should().Be(0);
    }

    // As above, but between the two blocks the site narrows to a neck that no cell of the terrain lies in.
    [Fact]
    public void A_block_apart_that_no_street_can_reach_is_told_and_keeps_its_homes()
    {
        var border = new Border([new(10, 446), new(380, 446), new(380, 490), new(400, 490), new(400, 446), new(1010, 446), new(1010, 574), new(400, 574), new(400, 500), new(380, 500), new(380, 574), new(10, 574)]);
        var site = new VillageGround(
            StreetFrame.Straight(Middle, 0), border,
            Grids.Build(35, 35, 30, (_, _) => 0,
                ground: (column, _) => column is >= 12 and <= 14 or >= 20 and <= 22 ? Ground.Floods : Ground.Buildable,
                inside: (column, row) => border.Holds(new Point(column * 30, row * 30))));

        var village = Draw(Wanted(20, Hotel), longestSideMetres: 100, site);

        village.Blocks.Select(block => block.Slot).Should().Equal(BlockSlot.Middle, new BlockSlot(0, -2));
        village.BlocksNotJoined.Should().Equal(new BlockSlot(0, -2));
        village.Streets.Should().NotContain(street => street.Line[0] == new Point(460, 510));
        village.Homes.Should().OnlyContain(home => home.Block == new BlockSlot(0, -2));
        village.HomesMissing.Should().BeEmpty();
    }

    [Fact]
    public void Sport_lies_in_the_free_block_nearest_to_the_school()
    {
        var school = new ServiceWanted("school", 800, VillageZone.BesideTheCore, null);
        var sport = new ServiceWanted("sport", 10_000, VillageZone.OutsideTheCore, null);

        var village = Draw(Wanted(60, Hotel, school) with { Beside = [new BesideWanted(sport, "school")] }, longestSideMetres: 100);

        var schoolBlock = village.Services.Single(plot => plot.Wanted == school).Block;
        village.Services.Single(plot => plot.Wanted == sport).Block.StepsSquaredTo(schoolBlock).Should().Be(1);
    }

    private static DrawnVillage OnBentStreets()
    {
        var middle = new Point(1500, 1500);
        var grid = Grids.Build(101, 101, 30, (column, row) => 0.1 * column * 30 + 0.02 * row * 30 + 5 * Math.Sin(row / 4.0));
        var site = new VillageGround(
            StreetFrame.AlongContours(grid, middle, 0, 1500, DemoAssumptions.ContourStreet), Grids.Rectangle(10, 10, 2990, 2990), grid);
        var wanted = new VillageWanted(
            [new("apartments", 127, 1200, 30), new("tiny", 18, 100, 1), new("townhomes", 73, 200, 1), new("courtyard", 36, 250, 1),
             new("semi-detached", 55, 300, 1), new("single", 55, 450, 1), new("villas", 36, 700, 1)],
            [new("square", 1800, VillageZone.InTheCore, null), new("community", 4500, VillageZone.InTheCore, null),
             .. ParksAndPlaygrounds.InsideTheVillage(8000, 2000, 1, DemoAssumptions.Park)],
            [new(ParksAndPlaygrounds.BesideTheVillage(8000, DemoAssumptions.Park), null), new(new("sport", 10_000, VillageZone.OutsideTheCore, null), null)],
            Neighbourhoods: 1, Entrances: []);
        return Draw(wanted, longestSideMetres: 100, site);
    }

    private static List<GroundRectangle> PlotsOf(DrawnVillage village) =>
        [.. village.Homes.Select(home => home.OnTheGround), .. village.Services.Select(plot => plot.OnTheGround)];

    [Fact]
    public void On_bent_streets_everything_is_placed_and_no_plot_overlaps_another()
    {
        var village = OnBentStreets();

        village.HomesMissing.Should().BeEmpty();
        village.ServicesNotPlaced.Should().BeEmpty();
        PlotOverlaps.Count(PlotsOf(village)).Should().Be(0);
    }

    [Fact]
    public void On_bent_streets_no_plot_stands_in_a_street()
    {
        var village = OnBentStreets();

        var streets = village.Streets.SelectMany(street => street.Pieces).Select(piece => piece with { DepthMetres = piece.DepthMetres - 1 }).ToList();
        PlotsOf(village).Count(plot => streets.Any(street => PlotOverlaps.SharedSquareMetres(plot, street) > 1)).Should().Be(0);
    }

    [Fact]
    public void On_bent_streets_every_service_lies_within_a_few_metres_of_a_street()
    {
        var village = OnBentStreets();

        var streets = village.Streets.SelectMany(street => street.Pieces).ToList();
        village.Services.Select(plot => plot.OnTheGround with { WidthMetres = plot.OnTheGround.WidthMetres + 10, DepthMetres = plot.OnTheGround.DepthMetres + 10 })
            .Should().OnlyContain(plot => streets.Any(plot.Overlaps));
    }

    [Fact]
    public void The_same_village_is_drawn_twice()
    {
        var (first, second) = (Draw(Wanted(100, Hotel)), Draw(Wanted(100, Hotel)));

        first.BlockSideMetres.Should().Be(second.BlockSideMetres);
        first.Homes.Should().Equal(second.Homes);
        first.Services.Should().Equal(second.Services);
    }
}
