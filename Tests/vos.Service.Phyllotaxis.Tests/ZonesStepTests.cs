using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using vos.Service.Phyllotaxis.Services;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The site is a square from 25 m below 0 to 1,025 m, and the village's middle lies at 500 m east and north where no zone moves it.
public class ZonesStepTests
{
    private const double EdgeOfTheWestPart = 600;
    private const string ZoneLeavesNoRoom = "zoneLeavesNoRoom";

    private static readonly object WholeSite = ModelOfAStudy.Polygon(-25, -25, 1025, 1025);
    private static readonly object WestPart = ModelOfAStudy.Polygon(-25, -25, EdgeOfTheWestPart, 1025);

    private static ModelOfAStudy AVillage(double homes = 20, double footprintSquareMetresPerHome = 20)
    {
        var model = new ModelOfAStudy();
        model.AddHomes("Townhome", homes, plots: homes, plotSquareMetres: 200, footprintSquareMetresPerHome);
        return model;
    }

    private static IEnumerable<Point> CornersOfTheHomes(ModelOfAStudy model) =>
        model.Held(PhyllotaxisRoles.HomePlot).SelectMany(plot => FacilityStepTests.OnTheGround(plot).Corners);

    private static IReadOnlyList<string> Reasons(ModelOfAStudy model) => model.Words(PhyllotaxisRoles.FoundNoPlaceBecause);

    [Fact]
    public async Task The_village_lies_outside_a_zone_that_does_not_allow_homes()
    {
        var model = AVillage();
        model.AddAZone(WestPart, LandUse.Homes);

        await VillageStepTests.RunAsync(model);

        model.Places(PhyllotaxisRoles.VillageCore).Single().EastMetres.Should().BeGreaterThan(EdgeOfTheWestPart);
        model.Held(PhyllotaxisRoles.HomePlot).Should().HaveCount(20);
        CornersOfTheHomes(model).Should().OnlyContain(corner => corner.East > EdgeOfTheWestPart - 0.1);
        Reasons(model).Should().NotContain(ZoneLeavesNoRoom);
    }

    [Fact]
    public async Task Where_no_zone_allows_homes_the_study_says_that_the_zones_limit_the_ground()
    {
        var model = AVillage();
        model.AddAZone(WholeSite, LandUse.Homes);

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.HomePlot).Should().BeEmpty();
        Reasons(model).Should().Contain(["homesDoNotFit", ZoneLeavesNoRoom]).And.NotContain("noDryGroundForTheCore");
    }

    [Fact]
    public async Task A_zone_is_no_reason_for_a_use_that_it_does_not_limit()
    {
        var model = AVillage(homes: 5000);
        model.Inputs["longestWalkToAMosqueOrSoukMetres"] = 150;
        model.AddAZone(WholeSite, LandUse.FoodProduction);

        await VillageStepTests.RunAsync(model);

        Reasons(model).Should().Contain("homesDoNotFit").And.NotContain(ZoneLeavesNoRoom);
    }

    [Fact]
    public async Task A_zone_outside_the_border_changes_nothing()
    {
        var (with, without) = (AVillage(homes: 5000), AVillage(homes: 5000));
        foreach (var model in new[] { with, without }) model.Inputs["longestWalkToAMosqueOrSoukMetres"] = 150;
        with.AddAZone(ModelOfAStudy.Polygon(1100, -25, 1500, 1025), LandUse.Homes);

        await VillageStepTests.RunAsync(with);
        await VillageStepTests.RunAsync(without);

        Reasons(with).Should().Equal(Reasons(without));
        with.Held(PhyllotaxisRoles.HomePlot).Should().HaveCount(without.Held(PhyllotaxisRoles.HomePlot).Count);
    }

    [Theory]
    [InlineData(9, 4)]
    [InlineData(10, 0)]
    public async Task A_home_stands_only_where_its_building_fits_behind_the_distance_to_the_street(double toAStreet, int homes)
    {
        var model = AVillage(homes: 4, footprintSquareMetresPerHome: 104);
        model.LimitTheZone(model.AddAZone(WholeSite), PhyllotaxisRoles.LeastDistanceToAStreet, toAStreet);

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.HomePlot).Should().HaveCount(homes);
        Reasons(model).Contains(ZoneLeavesNoRoom).Should().Be(homes == 0);
    }

    [Fact]
    public async Task No_home_stands_nearer_to_the_border_than_its_zone_states()
    {
        var model = AVillage(homes: 4000);
        model.LimitTheZone(model.AddAZone(WholeSite), PhyllotaxisRoles.LeastDistanceToTheBorder, 300);

        await VillageStepTests.RunAsync(model);

        CornersOfTheHomes(model).Should().NotBeEmpty().And.OnlyContain(corner =>
            corner.East > 274.9 && corner.East < 725.1 && corner.North > 274.9 && corner.North < 725.1);
        Reasons(model).Should().Contain(ZoneLeavesNoRoom);
    }

    [Fact]
    public async Task Each_of_two_zones_holds_with_its_own_limits()
    {
        var model = AVillage(homes: 4000);
        model.LimitTheZone(model.AddAZone(ModelOfAStudy.Polygon(-25, -25, 500, 1025)), PhyllotaxisRoles.LeastDistanceToTheBorder, 400);
        model.LimitTheZone(model.AddAZone(ModelOfAStudy.Polygon(500, -25, 1025, 1025)), PhyllotaxisRoles.LeastDistanceToTheBorder, 200);

        await VillageStepTests.RunAsync(model);

        var (west, east) = (CornersOfTheHomes(model).Where(corner => corner.East < 499.9), CornersOfTheHomes(model).Where(corner => corner.East > 500.1));
        west.Should().NotBeEmpty().And.OnlyContain(corner => corner.East > 374.9 && corner.North > 374.9 && corner.North < 625.1);
        east.Should().Contain(corner => corner.East > 700)
            .And.OnlyContain(corner => corner.East < 825.1 && corner.North > 174.9 && corner.North < 825.1);
    }

    [Fact]
    public async Task The_first_reservoirs_keep_out_of_a_zone_that_does_not_allow_them()
    {
        var model = new ModelOfAStudy();
        model.AddAZone(ModelOfAStudy.Polygon(-25, -25, 160, 1025), LandUse.Reservoirs);

        await VillageStepTests.RunAsync(model);

        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().HaveCount(3).And.OnlyContain(place => place.EastMetres > 199.9);
    }

    [Theory]
    [InlineData(LandUse.Reservoirs, "tooFewReservoirPlaces")]
    [InlineData(LandUse.WindTurbines, "noWindTurbinePlace")]
    public async Task A_use_that_no_zone_allows_has_no_place_and_the_study_says_why(LandUse use, string reason)
    {
        var model = new ModelOfAStudy();
        model.AddAZone(WholeSite, use);

        await VillageStepTests.RunAsync(model);

        Reasons(model).Should().Equal(reason, ZoneLeavesNoRoom);
    }

    [Fact]
    public async Task A_zone_whose_shape_cannot_be_read_is_told()
    {
        var model = AVillage();
        model.AddAZone(new { type = "Point", coordinates = new[] { 0.0, 0.0 } }, LandUse.Homes);

        await VillageStepTests.RunAsync(model);

        model.Words(PhyllotaxisRoles.DidNotLookAt).Should().Contain("sharedShapeNotRead");
        model.Held(PhyllotaxisRoles.HomePlot).Should().HaveCount(20);
    }

    [Fact]
    public async Task A_model_that_declares_nothing_of_zones_draws_the_village_as_one_without_a_zone()
    {
        var (undeclared, without) = (AVillage(), AVillage());
        foreach (var role in PlacementReading.RolesOfZones) undeclared.Undeclare(role);

        await VillageStepTests.RunAsync(undeclared);
        await VillageStepTests.RunAsync(without);

        CornersOfTheHomes(undeclared).Should().NotBeEmpty().And.Equal(CornersOfTheHomes(without));
        Reasons(undeclared).Should().Equal(Reasons(without));
    }

    [Fact]
    public void A_model_that_declares_zones_only_in_part_is_refused()
    {
        var model = new ModelOfAStudy();
        model.Undeclare(LandIntakeRoles.DoesNotAllow);

        FluentActions.Invoking(() => PlacementReading.Of(model.Snapshot(), model.Study)).Should().Throw<NodeFailedException>().WithMessage("*doesNotAllow*");
    }

    [Fact]
    public void The_limits_that_a_zone_holds_are_asked_for()
    {
        var selector = PlacementReading.Selector(Guid.NewGuid());

        selector.Traverse!.Single(rule => rule.PredicateRole == PlatformRoles.Holding.Id).Depth.Should().Be(2);
        selector.Relationships!.Select(rule => rule.PredicateRole).Should().Contain([LandIntakeRoles.DoesNotAllow.Id, LandIntakeRoles.Limits.Id]);
    }
}
