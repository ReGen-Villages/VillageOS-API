using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phyllotaxis.Placement;
using vos.Service.Phyllotaxis.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The site is a square of 1,050 m, and the village's middle lies at 500 m east and north.
public class VillageStepTests
{
    private const string LayoutStamp = "layoutWorkedOutAt";
    private const string Overlapping = "overlappingPlots";
    private const string Land = "drawnVillageSquareMetres";

    private static ModelOfAStudy AVillage(double townhomes = 20)
    {
        var model = new ModelOfAStudy();
        model.AddHomes("Townhome", homes: townhomes, plots: townhomes, plotSquareMetres: 200);
        return model;
    }

    private static double Sum(ModelOfAStudy model, Role kind, string figure) => model.Held(kind).Sum(thing => thing.StatedNumber(figure)!.Value);

    private static List<SnapshotThing> PlotsFor(ModelOfAStudy model, Role kind, Guid element) =>
        [.. model.Held(kind).Where(plot => model.Along(plot.Id, PhyllotaxisRoles.PlotFor).Contains(element))];

    [Fact]
    public async Task The_village_is_written_with_the_places_in_one_request()
    {
        var model = AVillage();
        var townhomes = model.Figures.Keys.Single();

        await RunAsync(model);

        model.Fragments.Should().ContainSingle();
        var plots = model.Held(PhyllotaxisRoles.HomePlot);
        plots.Should().HaveCount(20);
        plots.Should().OnlyContain(plot => model.Along(plot.Id, PhyllotaxisRoles.PlotFor).SequenceEqual(new[] { townhomes }));
        var blocks = model.Held(PhyllotaxisRoles.VillageBlock).Select(block => block.Id).ToList();
        blocks.Should().NotBeEmpty();
        plots.Should().OnlyContain(plot => blocks.Contains(model.Along(plot.Id, PhyllotaxisRoles.StandsIn).Single()));
        model.Held(PhyllotaxisRoles.VillageStreet).Should().NotBeEmpty();
        plots.Select(plot => plot.StatedWholeNumber("number")).Should().BeEquivalentTo(Enumerable.Range(1, 20).Select(number => (long?)number));
    }

    [Fact]
    public async Task The_time_the_overlaps_and_the_villages_land_are_stated_once_a_village_is_drawn()
    {
        var model = AVillage();

        await RunAsync(model);

        var study = model.Thing(model.Study);
        study.Properties[LayoutStamp].Value.GetDateTime().Should().Be(ModelOfAStudy.Now.UtcDateTime);
        study.StatedWholeNumber(Overlapping).Should().Be(0);
        study.StatedNumber(Land)!.Value.Should().BeGreaterThan(Sum(model, PhyllotaxisRoles.VillageBlock, "landSquareMetres"))
            .And.BeLessThan(Sum(model, PhyllotaxisRoles.VillageBlock, "landSquareMetres") + Sum(model, PhyllotaxisRoles.VillageStreet, "landSquareMetres"));
    }

    [Fact]
    public async Task A_second_run_with_nothing_changed_writes_only_the_two_times()
    {
        var model = AVillage();
        model.AddService("Hotel", PhyllotaxisRoles.InTheCore, plots: 1, landSquareMetres: 3000);
        await RunAsync(model);

        model.ModelTime = ModelOfAStudy.Now.AddMinutes(1);
        await RunAsync(model);

        var again = model.Fragments[1];
        var written = again.GetProperty("Things").EnumerateArray().Should().ContainSingle().Subject;
        written.GetProperty("Properties").EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo(PlacesFragment.Stamp, LayoutStamp);
        again.GetProperty("Relationships").GetArrayLength().Should().Be(0);
        again.GetProperty("Retractions").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Homes_no_longer_drawn_leave_the_study_keep_their_element_and_are_used_again()
    {
        var model = AVillage();
        var townhomes = model.Figures.Keys.Single();
        await RunAsync(model);
        var twenty = model.Held(PhyllotaxisRoles.HomePlot).Select(plot => plot.Id).ToList();

        model.Figures[townhomes]["homes"] = model.Figures[townhomes]["plots"] = 5;
        await RunAsync(model);
        var five = model.Held(PhyllotaxisRoles.HomePlot).Select(plot => plot.Id).ToList();

        five.Should().HaveCount(5).And.BeSubsetOf(twenty);
        twenty.Should().OnlyContain(plot => model.Along(plot, PhyllotaxisRoles.PlotFor).Contains(townhomes));

        model.Figures[townhomes]["homes"] = model.Figures[townhomes]["plots"] = 20;
        await RunAsync(model);
        model.Held(PhyllotaxisRoles.HomePlot).Select(plot => plot.Id).Should().BeEquivalentTo(twenty);
    }

    [Fact]
    public async Task What_a_project_copied_is_used_again_and_a_released_home_is_found_through_its_element()
    {
        var model = AVillage();
        var townhomes = model.Figures.Keys.Single();
        await RunAsync(model);
        model.GiveEveryPlaceANewIdentifierAsAPromotionDoes();
        var copied = PhyllotaxisRoles.Drawn.SelectMany(model.Held).Select(thing => thing.Id).ToList();

        model.Figures[townhomes]["homes"] = model.Figures[townhomes]["plots"] = 5;
        await RunAsync(model);
        model.Figures[townhomes]["homes"] = model.Figures[townhomes]["plots"] = 20;
        await RunAsync(model);

        model.CountOf(PhyllotaxisRoles.HomePlot).Should().Be(20);
        model.Held(PhyllotaxisRoles.HomePlot).Select(plot => plot.Id).Should().HaveCount(20).And.BeSubsetOf(copied);
    }

    // 10.4, 10.3 and 10.3 homes are 31 in all; rounded one by one they would be 30.
    [Fact]
    public async Task Parts_of_homes_are_rounded_so_that_the_total_stays_the_nearest_whole_number()
    {
        var model = new ModelOfAStudy();
        var elements = new[] { ("Townhome", 10.4), ("Villa", 10.3), ("TinyHome", 10.3) }
            .Select(kind => model.AddHomes(kind.Item1, kind.Item2, kind.Item2, 200)).ToList();

        await RunAsync(model);

        elements.Select(element => PlotsFor(model, PhyllotaxisRoles.HomePlot, element).Count).Should().Equal(11, 10, 10);
    }

    [Fact]
    public async Task An_apartment_building_is_one_plot_with_its_homes()
    {
        var model = new ModelOfAStudy();
        model.AddHomes("ApartmentBuilding", homes: 40, plots: 2, plotSquareMetres: 1200);

        await RunAsync(model);

        model.Held(PhyllotaxisRoles.HomePlot).Should().HaveCount(2);
        Sum(model, PhyllotaxisRoles.HomePlot, "homes").Should().Be(40);
    }

    [Fact]
    public async Task A_service_keeps_its_land_and_one_that_is_left_out_gets_no_plot()
    {
        var model = AVillage();
        var hotel = model.AddService("Hotel", PhyllotaxisRoles.InTheCore, plots: 1, landSquareMetres: 3000);
        var library = model.AddService("Library", PhyllotaxisRoles.InTheCore, plots: 0, landSquareMetres: 0);

        await RunAsync(model);

        var plot = PlotsFor(model, PhyllotaxisRoles.ServicePlot, hotel).Should().ContainSingle().Subject;
        (plot.StatedNumber("widthMetres")!.Value * plot.StatedNumber("depthMetres")!.Value).Should().BeApproximately(3000, 1e-6);
        PlotsFor(model, PhyllotaxisRoles.ServicePlot, library).Should().BeEmpty();
    }

    [Fact]
    public async Task The_village_square_is_a_plot_for_no_element()
    {
        var model = AVillage();
        model.Inputs["villageSquareLandSquareMetres"] = 1800;

        await RunAsync(model);

        var square = model.Held(PhyllotaxisRoles.ServicePlot).Should().ContainSingle().Subject;
        model.Along(square.Id, PhyllotaxisRoles.PlotFor).Should().BeEmpty();
        square.Name.Should().Contain("village square");
    }

    [Fact]
    public async Task Parks_and_playgrounds_take_the_land_the_study_counts_for_them()
    {
        var model = AVillage();
        var park = model.AddService(PhyllotaxisRoles.Park, PhyllotaxisRoles.InTheCore, plots: 1, landSquareMetres: 3000);
        var playground = model.AddService(PhyllotaxisRoles.Playground, PhyllotaxisRoles.InTheCore, plots: 1, landSquareMetres: 600);

        await RunAsync(model);

        double Land(Guid element) => PlotsFor(model, PhyllotaxisRoles.ServicePlot, element)
            .Sum(plot => plot.StatedNumber("widthMetres")!.Value * plot.StatedNumber("depthMetres")!.Value);
        PlotsFor(model, PhyllotaxisRoles.ServicePlot, playground).Should().HaveCount(3);
        PlotsFor(model, PhyllotaxisRoles.ServicePlot, park).Should().HaveCount(4);
        Land(park).Should().BeApproximately(3000, 1e-6);
        Land(playground).Should().BeApproximately(600, 1e-6);
    }

    [Fact]
    public async Task A_service_of_each_neighbourhood_stands_in_a_neighbourhood_of_its_own_and_the_middle_goes_to_the_main_one()
    {
        var model = AVillage(townhomes: 150);
        model.Inputs["neighbourhoods"] = 3;
        var market = model.AddService("NeighbourhoodMarket", PhyllotaxisRoles.InTheCore, 3, 1500, PhyllotaxisRoles.PerNeighbourhood);
        var worship = model.AddService(
            "NeighbourhoodPlaceOfWorship", PhyllotaxisRoles.InTheCore, 2, 1000, PhyllotaxisRoles.PerNeighbourhoodWithoutTheMainPlaceOfWorship);

        await RunAsync(model);

        IEnumerable<long?> NeighbourhoodsOf(Guid element) => PlotsFor(model, PhyllotaxisRoles.ServicePlot, element)
            .Select(plot => model.Thing(model.Along(plot.Id, PhyllotaxisRoles.StandsIn).Single()).StatedWholeNumber("neighbourhoodNumber"));
        NeighbourhoodsOf(market).Should().BeEquivalentTo(new long?[] { 1, 2, 3 });
        NeighbourhoodsOf(worship).Should().BeEquivalentTo(new long?[] { 2, 3 });
    }

    [Fact]
    public async Task A_service_with_more_plots_than_there_are_neighbourhoods_still_gets_them_all()
    {
        var model = AVillage(townhomes: 150);
        model.Inputs["neighbourhoods"] = 2;
        var market = model.AddService("NeighbourhoodMarket", PhyllotaxisRoles.InTheCore, 3, 1500, PhyllotaxisRoles.PerNeighbourhood);

        await RunAsync(model);

        PlotsFor(model, PhyllotaxisRoles.ServicePlot, market).Should().HaveCount(3);
    }

    [Fact]
    public async Task Sport_stands_outside_the_villages_blocks()
    {
        var model = AVillage();
        model.AddService(PhyllotaxisRoles.School, PhyllotaxisRoles.BesideTheCore, plots: 1, landSquareMetres: 2000);
        var sport = model.AddService("SportAndRecreation", PhyllotaxisRoles.OutsideTheCore, plots: 1, landSquareMetres: 5000);

        await RunAsync(model);

        var plot = PlotsFor(model, PhyllotaxisRoles.ServicePlot, sport).Should().ContainSingle().Subject;
        model.Along(plot.Id, PhyllotaxisRoles.StandsIn).Should().BeEmpty();
    }

    [Fact]
    public async Task An_entrance_is_joined_to_the_village_and_never_written()
    {
        var (without, with) = (AVillage(), AVillage());
        var entrance = with.MarkAnEntrance(1, 455, -25);
        with.MarkAnEntrance(2, 1025, 1025);

        await RunAsync(without);
        await RunAsync(with);

        without.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown");
        with.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().BeEmpty();
        with.Held(PhyllotaxisRoles.VillageStreet).Count.Should().BeGreaterThan(without.Held(PhyllotaxisRoles.VillageStreet).Count);
        with.Fragments.SelectMany(fragment => fragment.GetProperty("Things").EnumerateArray()).Select(thing => thing.GetProperty("Id").GetGuid())
            .Should().NotContain(entrance);
        with.Held(LandIntakeRoles.VillageEntrance).Should().HaveCount(2);
    }

    // The site's longest diagonal is 1,050 m times the square root of two, 1,485 m, so half of it is 742 m.
    [Theory]
    [InlineData(new[] { 100.0, 840 }, true)]
    [InlineData(new[] { 100.0, 845 }, false)]
    [InlineData(new[] { 100.0, 150, 845 }, false)]
    [InlineData(new[] { 100.0 }, false)]
    public async Task Entrances_are_too_close_when_no_two_lie_half_the_sites_longest_diagonal_apart(double[] eastOfEach, bool tooClose)
    {
        var model = AVillage();
        foreach (var (east, index) in eastOfEach.Select((east, index) => (east, index))) model.MarkAnEntrance(index + 1, east, -25);

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal(tooClose ? ["entrancesTooClose"] : Array.Empty<string>());
    }

    [Fact]
    public async Task Homes_and_services_that_do_not_fit_are_told()
    {
        var model = AVillage(townhomes: 5000);
        model.AddService("Hotel", PhyllotaxisRoles.InTheCore, plots: 1, landSquareMetres: 40_000);
        model.Inputs["longestWalkToAMosqueOrSoukMetres"] = 150;

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown", "homesDoNotFit", "servicesDoNotFit");
        model.Held(PhyllotaxisRoles.HomePlot).Should().NotBeEmpty();
    }

    // Homes stand as far as 380 m east of the middle, where the study counts 100 m of built land. A place on the eastern border is 500 m away from it.
    private static ModelOfAStudy AVillageThatGrowsPastItsCircle(double windTurbineToHomesMetres)
    {
        var model = AVillage(townhomes: 4000);
        model.Inputs["windTurbineToBuiltLandMetres"] = windTurbineToHomesMetres;
        model.Inputs["windTurbinePlacesShown"] = 20;
        return model;
    }

    [Fact]
    public async Task No_wind_turbine_stands_nearer_to_a_drawn_home_than_the_study_allows()
    {
        var model = AVillageThatGrowsPastItsCircle(windTurbineToHomesMetres: 200);

        await RunAsync(model);

        var homes = model.Held(PhyllotaxisRoles.HomePlot).Select(FacilityStepTests.OnTheGround).ToList();
        var turbines = model.Places(PhyllotaxisRoles.WindTurbinePlace).Select(place => new Point(place.EastMetres, place.NorthMetres)).ToList();
        turbines.Should().NotBeEmpty().And.OnlyContain(turbine => homes.Min(home => home.DistanceTo(turbine)) >= 199.9);
        model.Thing(model.Study).StatedWholeNumber("windTurbinePlacesThatFit").Should().Be(turbines.Count);
    }

    [Fact]
    public async Task Where_the_drawn_homes_leave_no_place_for_a_wind_turbine_the_study_is_told_nought_and_the_reason()
    {
        var model = AVillageThatGrowsPastItsCircle(windTurbineToHomesMetres: 400);

        await RunAsync(model);

        model.Thing(model.Study).StatedWholeNumber("windTurbinePlacesThatFit").Should().Be(0);
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain("noWindTurbinePlace");
    }

    [Fact]
    public async Task Organic_streets_on_ground_too_flat_for_them_stay_straight_and_say_so()
    {
        var model = AVillage();
        model.Choose(PhyllotaxisRoles.OrganicStreets);

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown", "groundTooFlatForContourStreets");
    }

    // The circle of the built land covers the whole site, so only the drawn village shows where ground is left.
    private static ModelOfAStudy AVillageWhoseCircleCoversTheSite()
    {
        var model = AVillage();
        model.Inputs["builtLandRadiusMetres"] = 800;
        return model;
    }

    [Fact]
    public async Task A_study_that_places_the_village_first_finds_reservoir_places_on_the_ground_the_village_left_free()
    {
        var model = AVillageWhoseCircleCoversTheSite();
        await RunAsync(model);
        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain("tooFewReservoirPlaces");

        model.PlaceFirst(PhyllotaxisRoles.VillageFirst);
        await RunAsync(model);

        var places = model.Places(PhyllotaxisRoles.ReservoirPlace);
        places.Should().HaveCount(3);
        model.Along(model.Reservoirs[0], PhyllotaxisRoles.StandsOn).Should().Equal(places[0].Id);
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().NotContain("tooFewReservoirPlaces");
        var reservoir = new Point(places[0].EastMetres, places[0].NorthMetres);
        model.Held(PhyllotaxisRoles.HomePlot).Select(FacilityStepTests.OnTheGround).Should().OnlyContain(home => home.DistanceTo(reservoir) >= 69.9);
    }

    [Fact]
    public async Task Placing_the_reservoirs_first_again_gives_the_earlier_answer()
    {
        var model = AVillageWhoseCircleCoversTheSite();
        model.PlaceFirst(PhyllotaxisRoles.VillageFirst);
        await RunAsync(model);

        model.PlaceFirst(PhyllotaxisRoles.ReservoirsFirst);
        await RunAsync(model);

        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain("tooFewReservoirPlaces");
    }

    [Fact]
    public async Task Where_village_and_reservoirs_do_not_meet_both_orders_give_the_same_places()
    {
        var (reservoirsFirst, villageFirst) = (AVillage(), AVillage());
        villageFirst.PlaceFirst(PhyllotaxisRoles.VillageFirst);

        await RunAsync(reservoirsFirst);
        await RunAsync(villageFirst);

        foreach (var kind in PhyllotaxisRoles.Places)
            villageFirst.Places(kind).Select(place => place.ToTheMillimetre).Should().NotBeEmpty()
                .And.Equal(reservoirsFirst.Places(kind).Select(place => place.ToTheMillimetre));
    }

    // The ground is lowest at 300 m east, outside the circle of the built land and inside the drawn village.
    private static ModelOfAStudy AVillageOverTheLowestGround()
    {
        var model = AVillage(townhomes: 1000);
        model.SetGrid("terrainHeightGrid", (column, row) => 0.01 * new Point(50 * column, 50 * row).DistanceTo(new Point(300, 500)));
        model.SetGrid("drainageAreaGrid", (_, _) => 0.25);
        model.Inputs["windTurbineRotorDiameterMetres"] = 1;
        model.Inputs["energyPlaceSmallestSpacingMetres"] = 1;
        model.Inputs["windTurbinePlacesShown"] = 1000;
        return model;
    }

    private static List<Point> CentresOf(ModelOfAStudy model, Role kind) =>
        [.. model.Places(kind).Select(place => new Point(place.EastMetres, place.NorthMetres))];

    [Fact]
    public async Task A_village_placed_first_stands_on_the_ground_a_reservoir_would_have_taken()
    {
        var (reservoirsFirst, villageFirst) = (AVillageOverTheLowestGround(), AVillageOverTheLowestGround());
        villageFirst.PlaceFirst(PhyllotaxisRoles.VillageFirst);

        await RunAsync(reservoirsFirst);
        await RunAsync(villageFirst);

        var reservoir = CentresOf(reservoirsFirst, PhyllotaxisRoles.ReservoirPlace)[0];
        MetresToTheNearestHome(reservoirsFirst, reservoir).Should().BeGreaterThan(69.9);
        MetresToTheNearestHome(villageFirst, reservoir).Should().BeLessThan(60);
    }

    private static double MetresToTheNearestHome(ModelOfAStudy model, Point from) =>
        model.Held(PhyllotaxisRoles.HomePlot).Select(FacilityStepTests.OnTheGround).Min(home => home.DistanceTo(from));

    [Fact]
    public async Task Wind_turbines_keep_clear_of_the_reservoirs_that_are_placed_after_the_village()
    {
        var (reservoirsFirst, villageFirst) = (AVillageOverTheLowestGround(), AVillageOverTheLowestGround());
        villageFirst.PlaceFirst(PhyllotaxisRoles.VillageFirst);

        await RunAsync(reservoirsFirst);
        await RunAsync(villageFirst);

        var reservoirs = CentresOf(villageFirst, PhyllotaxisRoles.ReservoirPlace);
        reservoirs.Should().NotBeEmpty();
        reservoirs[0].DistanceTo(CentresOf(reservoirsFirst, PhyllotaxisRoles.ReservoirPlace)[0]).Should().BeGreaterThan(100);
        // The 100 m are kept from the middle of the reservoir's grid cell, which lies up to 36 m from its own middle.
        CentresOf(villageFirst, PhyllotaxisRoles.WindTurbinePlace).Should().NotBeEmpty()
            .And.OnlyContain(turbine => reservoirs.All(reservoir => reservoir.DistanceTo(turbine) > 100 - 36));
    }

    [Fact]
    public async Task While_no_village_is_drawn_the_reservoirs_have_places_in_both_orders()
    {
        var model = new ModelOfAStudy();
        model.PlaceFirst(PhyllotaxisRoles.VillageFirst);

        await RunAsync(model);

        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().HaveCount(3);
    }

    [Fact]
    public async Task While_the_homes_are_not_known_the_reservoirs_have_places_though_the_village_comes_first()
    {
        var model = AVillage();
        model.PlaceFirst(PhyllotaxisRoles.VillageFirst);
        model.Figures[model.Figures.Keys.Single()]["homes"] = null;

        await RunAsync(model);

        model.Held(PhyllotaxisRoles.HomePlot).Should().BeEmpty();
        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().HaveCount(3);
    }

    [Fact]
    public async Task A_reservoir_too_large_for_the_ground_the_village_left_free_is_given_as_the_reason()
    {
        var model = AVillage();
        model.PlaceFirst(PhyllotaxisRoles.VillageFirst);
        model.Inputs["reservoirsSurfaceSquareMetres"] = Math.PI * 600 * 600;

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain("tooFewReservoirPlaces");
    }

    [Fact]
    public async Task While_the_homes_are_not_known_no_village_is_drawn_and_an_earlier_one_is_taken_back()
    {
        var model = AVillage();
        var townhomes = model.Figures.Keys.Single();
        await RunAsync(model);

        model.Figures[townhomes]["homes"] = null;
        await RunAsync(model);

        PhyllotaxisRoles.Drawn.Should().OnlyContain(kind => model.Held(kind).Count == 0);
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("villageSizeNotKnown");
        model.Thing(model.Study).Properties[LayoutStamp].Value.ValueKind.Should().Be(JsonValueKind.Null);
        model.Thing(model.Study).Properties[Overlapping].Value.ValueKind.Should().Be(JsonValueKind.Null);
        model.Thing(model.Study).Properties[Land].Value.ValueKind.Should().Be(JsonValueKind.Null);
        model.Places(PhyllotaxisRoles.VillageCore).Should().ContainSingle();
    }

    [Fact]
    public async Task Homes_without_a_plot_to_stand_on_draw_no_village()
    {
        var model = AVillage();
        model.AddHomes("ApartmentBuilding", homes: 24, plots: 0, plotSquareMetres: 800);

        await RunAsync(model);

        PhyllotaxisRoles.Drawn.Should().OnlyContain(kind => model.Held(kind).Count == 0);
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("villageSizeNotKnown");
    }

    [Fact]
    public async Task A_study_that_asks_for_no_homes_and_no_services_draws_no_village_and_gives_no_reason()
    {
        var model = AVillage(townhomes: 0);

        await RunAsync(model);

        PhyllotaxisRoles.Drawn.Should().OnlyContain(kind => model.Held(kind).Count == 0);
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().BeEmpty();
        model.Thing(model.Study).Properties.Should().NotContainKey(LayoutStamp);
    }

    internal static async Task RunAsync(ModelOfAStudy model)
    {
        var node = new PhyllotaxisNode(
            new PerCallHttpClientFactory(new MockHttpMessageHandler(model.Answer)), NullLogger<PhyllotaxisNode>.Instance,
            "http://localhost:7243", new LaunchToken("svc-jwt"));
        var envelope = JsonSerializer.SerializeToElement(new { runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), inputs = new { subject = model.Study } });
        var response = await node.HandleNodeAsync(envelope, PassedOnRequestDeadline.None(CancellationToken.None));
        response.Result.Should().Be(NodeResponse.Succeeded, response.Error);
    }
}
