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

    [Fact]
    public void Sport_lies_in_the_free_block_nearest_to_the_school()
    {
        var school = new ServiceWanted("school", 800, VillageZone.BesideTheCore, null);
        var sport = new ServiceWanted("sport", 10_000, VillageZone.OutsideTheCore, null);

        var village = Draw(Wanted(60, Hotel, school) with { Beside = [new BesideWanted(sport, "school")] }, longestSideMetres: 100);

        var schoolBlock = village.Services.Single(plot => plot.Wanted == school).Block;
        village.Services.Single(plot => plot.Wanted == sport).Block.StepsSquaredTo(schoolBlock).Should().Be(1);
    }

    [Fact]
    public void On_bent_streets_no_plot_overlaps_another_and_no_home_stands_in_a_street()
    {
        var middle = new Point(1500, 1500);
        var grid = Grids.Build(101, 101, 30, (column, row) => 0.1 * column * 30 + 0.02 * row * 30 + 5 * Math.Sin(row / 4.0));
        var site = new VillageGround(
            StreetFrame.AlongContours(grid, middle, 0, 1500, DemoAssumptions.ContourStreet), Grids.Rectangle(10, 10, 2990, 2990), grid);
        var wanted = new VillageWanted(
            [new("apartments", 127, 1200, 30), new("tiny", 18, 100, 1), new("townhomes", 73, 200, 1), new("single", 55, 450, 1), new("villas", 36, 700, 1)],
            [new("square", 1800, VillageZone.InTheCore, null), new("community", 4500, VillageZone.InTheCore, null),
             .. ParksAndPlaygrounds.InsideTheVillage(8000, 2000, 1, DemoAssumptions.Park)],
            [], Neighbourhoods: 1, Entrances: []);

        var village = Draw(wanted, longestSideMetres: 100, site);

        village.HomesMissing.Should().BeEmpty();
        PlotOverlaps.Count([.. village.Homes.Select(home => home.OnTheGround), .. village.Services.Select(plot => plot.OnTheGround)]).Should().Be(0);
        var streets = village.Streets.SelectMany(street => street.Pieces).Select(piece => piece with { DepthMetres = piece.DepthMetres - 1 }).ToList();
        village.Homes.Count(home => streets.Any(street => PlotOverlaps.SharedSquareMetres(home.OnTheGround, street) > 1)).Should().Be(0);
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
