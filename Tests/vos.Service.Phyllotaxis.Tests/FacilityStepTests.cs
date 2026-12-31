using FluentAssertions;
using vos.Service.Phyllotaxis.Placement;
using vos.Service.Phyllotaxis.Services;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

// The site is a square of 1,050 m that rises to the east, its village stands near the middle, and the wind blows from the south-west.
public class FacilityStepTests
{
    private const double MetresFromHomes = 300;

    private static ModelOfAStudy AVillage()
    {
        var model = new ModelOfAStudy();
        model.AddHomes("Townhome", homes: 20, plots: 20, plotSquareMetres: 200);
        return model;
    }

    private static (ModelOfAStudy Model, Guid South, Guid NorthEast) AVillageWithTwoEntrances(double parkingFloorSquareMetres = 6000)
    {
        var model = AVillage();
        model.Inputs["mobilityHubs"] = 1;
        model.Inputs["parkingFloorSquareMetres"] = parkingFloorSquareMetres;
        return (model, model.MarkAnEntrance(1, 455, -25), model.MarkAnEntrance(2, 1025, 1025));
    }

    internal static GroundRectangle OnTheGround(SnapshotThing plot) => new(
        new Point(
            (plot.StatedNumber("longitude")!.Value - ModelOfAStudy.OriginLongitude) / ModelOfAStudy.LongitudeStep * ModelOfAStudy.CellMetres,
            (plot.StatedNumber("latitude")!.Value - ModelOfAStudy.OriginLatitude) / ModelOfAStudy.LatitudeStep * ModelOfAStudy.CellMetres),
        plot.StatedNumber("widthMetres")!.Value, plot.StatedNumber("depthMetres")!.Value, plot.StatedNumber("bearingDegrees")!.Value);

    private static double LandOf(SnapshotThing plot) => plot.StatedNumber("widthMetres")!.Value * plot.StatedNumber("depthMetres")!.Value;

    private static SnapshotThing PlotFor(ModelOfAStudy model, Role kind, Guid element) =>
        model.Held(kind).Should().ContainSingle(plot => model.Along(plot.Id, PhyllotaxisRoles.PlotFor).Contains(element)).Subject;

    // Half the floor each on three levels is 1,000 square metres, and the hub itself takes 1,000 more.
    [Fact]
    public async Task Each_entrance_gets_a_hub_with_its_part_of_the_parking()
    {
        var (model, south, northEast) = AVillageWithTwoEntrances();

        await VillageStepTests.RunAsync(model);

        var hubs = model.Held(PhyllotaxisRoles.MobilityHubPlot);
        hubs.Select(hub => (hub.StatedWholeNumber("number"), model.Along(hub.Id, PhyllotaxisRoles.BesideEntrance).Single()))
            .Should().BeEquivalentTo(new (long?, Guid)[] { (1, south), (2, northEast) });
        hubs.Should().OnlyContain(hub => hub.StatedNumber("parkingFloorSquareMetres") == 3000 && hub.StatedWholeNumber("parkingLevels") == 3);
        hubs.Should().OnlyContain(hub => Math.Abs(LandOf(hub) - 2000) < 1e-6);
        var core = model.Places(PhyllotaxisRoles.VillageCore).Single();
        hubs.Should().OnlyContain(hub =>
            Math.Abs(hub.StatedNumber("distanceFromTheVillageCoreMetres")!.Value
                - OnTheGround(hub).Middle.DistanceTo(new Point(core.EastMetres, core.NorthMetres))) < 0.01);
    }

    [Fact]
    public async Task An_entrance_switched_off_leaves_all_the_parking_to_the_other()
    {
        var (model, south, northEast) = AVillageWithTwoEntrances();
        model.SwitchOffTheHubAt(south);

        await VillageStepTests.RunAsync(model);

        var hub = model.Held(PhyllotaxisRoles.MobilityHubPlot).Should().ContainSingle().Subject;
        model.Along(hub.Id, PhyllotaxisRoles.BesideEntrance).Should().Equal(northEast);
        hub.StatedNumber("parkingFloorSquareMetres").Should().Be(6000);
    }

    [Fact]
    public async Task With_every_entrance_switched_off_there_is_no_hub_and_the_study_says_why()
    {
        var (model, south, northEast) = AVillageWithTwoEntrances();
        model.SwitchOffTheHubAt(south);
        model.SwitchOffTheHubAt(northEast);

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.MobilityHubPlot).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("noEntranceWithAMobilityHub");
    }

    [Fact]
    public async Task A_study_without_cars_has_hubs_without_parking()
    {
        var (model, _, _) = AVillageWithTwoEntrances(parkingFloorSquareMetres: 0);

        await VillageStepTests.RunAsync(model);

        var hubs = model.Held(PhyllotaxisRoles.MobilityHubPlot);
        hubs.Should().HaveCount(2).And.OnlyContain(hub => hub.StatedNumber("parkingFloorSquareMetres") == 0 && Math.Abs(LandOf(hub) - 1000) < 1e-6);
    }

    [Theory]
    [InlineData("mobilityHubs", 0.0)]
    [InlineData("mobilityHubs", null)]
    [InlineData("parkingFloorSquareMetres", null)]
    public async Task Without_people_or_while_the_parking_is_not_known_no_hub_is_asked_for(string figure, double? value)
    {
        var (model, _, _) = AVillageWithTwoEntrances();
        model.Inputs[figure] = value;

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.MobilityHubPlot).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().BeEmpty();
    }

    // 150,000 square metres of floor on three levels need a square of more than 130 m.
    [Fact]
    public async Task A_hub_too_large_for_its_longest_side_is_said_not_to_fit()
    {
        var (model, _, _) = AVillageWithTwoEntrances(parkingFloorSquareMetres: 300_000);

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.MobilityHubPlot).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("mobilityHubDoesNotFit");
    }

    private static async Task<(IReadOnlyList<GroundRectangle> Parks, IReadOnlyList<GroundRectangle> Plants)> ParksAndPlants(int plants, Role? first = null)
    {
        var model = AVillage();
        model.AddService("SportAndRecreation", PhyllotaxisRoles.OutsideTheCore, plots: 1, landSquareMetres: 4000);
        for (var number = 1; number <= plants; number++) model.AddTechnical($"Plant{number}", landSquareMetres: 1500);
        if (first is not null) model.PlaceFirstBesideTheVillage(first);

        await VillageStepTests.RunAsync(model);

        return ([.. model.Held(PhyllotaxisRoles.ServicePlot).Select(OnTheGround)], [.. model.Held(PhyllotaxisRoles.TechnicalPlot).Select(OnTheGround)]);
    }

    [Fact]
    public async Task A_study_that_chose_no_order_beside_the_village_has_the_parks_first()
    {
        var alone = await ParksAndPlants(plants: 0);

        var (parks, plants) = await ParksAndPlants(plants: 12);

        parks.Should().ContainSingle().And.Equal(alone.Parks);
        plants.Should().HaveCount(12);
        (await ParksAndPlants(plants: 12, first: PhyllotaxisRoles.ParksFirst)).Parks.Should().Equal(alone.Parks);
    }

    [Fact]
    public async Task A_study_that_places_the_plants_first_has_a_plant_on_the_ground_of_its_park_which_then_finds_no_place()
    {
        var parkAlone = (await ParksAndPlants(plants: 0)).Parks.Should().ContainSingle().Subject;

        var (parks, plants) = await ParksAndPlants(plants: 12, first: PhyllotaxisRoles.PlantsFirst);

        plants.Should().HaveCount(12).And.Contain(plant => plant.Overlaps(parkAlone));
        parks.Should().BeEmpty();
    }

    [Fact]
    public async Task Each_technical_plant_gets_a_plot_for_its_element_and_the_land_without_an_element_a_plot_of_its_own_kind()
    {
        var model = AVillage();
        var reuse = model.AddTechnical("GreyWaterReuse", landSquareMetres: 1200);
        var leftOut = model.AddTechnical("DesalinationPlant", landSquareMetres: 0);
        var notKnown = model.AddTechnical("LivingMachine", landSquareMetres: null);
        model.Inputs["utilitiesLandHectares"] = 0.2;
        model.Inputs["stormWaterBasinLandHectares"] = 0.3;
        model.Inputs["wasteSortingYardLandHectares"] = 0.1;

        await VillageStepTests.RunAsync(model);

        LandOf(PlotFor(model, PhyllotaxisRoles.TechnicalPlot, reuse)).Should().BeApproximately(1200, 1e-6);
        model.Held(PhyllotaxisRoles.TechnicalPlot).SelectMany(plot => model.Along(plot.Id, PhyllotaxisRoles.PlotFor)).Should().NotContain([leftOut, notKnown]);
        foreach (var (kind, squareMetres) in new[]
                 {
                     (PhyllotaxisRoles.UtilitiesPlot, 2000), (PhyllotaxisRoles.StormWaterBasinPlot, 3000), (PhyllotaxisRoles.WasteSortingYardPlot, 1000),
                 })
        {
            var plot = model.Held(kind).Should().ContainSingle().Subject;
            LandOf(plot).Should().BeApproximately(squareMetres, 1e-6);
            model.Along(plot.Id, PhyllotaxisRoles.PlotFor).Should().BeEmpty();
        }

        model.Words(PhyllotaxisRoles.FoundNoPlotFor).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown");
    }

    [Fact]
    public async Task What_smells_stands_downwind_and_away_from_every_home()
    {
        var model = AVillage();
        var livingMachine = model.AddTechnical("LivingMachine", 1000, PhyllotaxisRoles.OdorousFacility);
        model.Inputs["wasteSortingYardLandHectares"] = 0.1;

        await VillageStepTests.RunAsync(model);

        var homes = model.Held(PhyllotaxisRoles.HomePlot).Select(OnTheGround).ToList();
        var core = model.Places(PhyllotaxisRoles.VillageCore).Single();
        foreach (var plot in new[] { PlotFor(model, PhyllotaxisRoles.TechnicalPlot, livingMachine), model.Held(PhyllotaxisRoles.WasteSortingYardPlot).Single() }.Select(OnTheGround))
        {
            plot.Middle.East.Should().BeGreaterThan(core.EastMetres);
            plot.Middle.North.Should().BeGreaterThan(core.NorthMetres);
            homes.Should().OnlyContain(home => home.DistanceTo(plot) > MetresFromHomes - 0.01);
        }
    }

    [Fact]
    public async Task Without_a_wind_what_smells_has_no_plot_and_is_named()
    {
        var model = AVillage();
        model.AddTechnical("LivingMachine", 1000, PhyllotaxisRoles.OdorousFacility);
        model.Inputs["wasteSortingYardLandHectares"] = 0.1;
        model.Inputs["prevailingWindFromDegrees"] = null;

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.TechnicalPlot).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlotFor).Should().Equal("Willow Bend LivingMachine", "wasteSortingYardPlot");
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown", "windDirectionNotKnown");
    }

    [Fact]
    public async Task Once_the_wind_is_known_a_plant_that_smells_has_its_plot_and_the_reason_is_gone()
    {
        var model = AVillage();
        var livingMachine = model.AddTechnical("LivingMachine", 1000, PhyllotaxisRoles.OdorousFacility);
        model.Inputs["prevailingWindFromDegrees"] = null;
        await VillageStepTests.RunAsync(model);
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain("windDirectionNotKnown");

        model.Inputs["prevailingWindFromDegrees"] = 225;
        await VillageStepTests.RunAsync(model);

        PlotFor(model, PhyllotaxisRoles.TechnicalPlot, livingMachine).Should().NotBeNull();
        model.Words(PhyllotaxisRoles.FoundNoPlotFor).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown");
    }

    // Everything but a square of 300 m round the village is protected, and no point in it is 300 m from every home.
    [Fact]
    public async Task A_plant_whose_only_ground_is_protected_has_no_plot_and_is_named_with_the_reason()
    {
        var model = AVillage();
        var livingMachine = model.AddTechnical("LivingMachine", 1000, PhyllotaxisRoles.OdorousFacility);
        await VillageStepTests.RunAsync(model);
        PlotFor(model, PhyllotaxisRoles.TechnicalPlot, livingMachine).Should().NotBeNull();

        model.ShareALayer(model.ProtectedArea, ModelOfAStudy.Collection(
            ModelOfAStudy.Polygon(-25, -25, 350, 1025), ModelOfAStudy.Polygon(650, -25, 1025, 1025),
            ModelOfAStudy.Polygon(350, -25, 650, 350), ModelOfAStudy.Polygon(350, 650, 650, 1025)));
        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.HomePlot).Should().NotBeEmpty();
        model.Held(PhyllotaxisRoles.TechnicalPlot).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlotFor).Should().Equal("Willow Bend LivingMachine");
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain("technicalPlotDoesNotFit");
    }

    [Fact]
    public async Task The_basin_stands_on_low_ground_and_the_fog_mesh_on_high_ground()
    {
        var model = AVillage();
        var mesh = model.AddTechnical("FogCollection", 1000, PhyllotaxisRoles.HighGroundFacility);
        model.Inputs["stormWaterBasinLandHectares"] = 0.3;

        await VillageStepTests.RunAsync(model);

        var core = model.Places(PhyllotaxisRoles.VillageCore).Single();
        var basin = OnTheGround(model.Held(PhyllotaxisRoles.StormWaterBasinPlot).Single());
        basin.Middle.East.Should().BeLessThan(core.EastMetres - 200);
        OnTheGround(PlotFor(model, PhyllotaxisRoles.TechnicalPlot, mesh)).Middle.East.Should().BeGreaterThan(core.EastMetres + 200);
    }

    private static double MetresToThePlace(ModelOfAStudy model, int place, Role kind)
    {
        var middle = model.Places(PhyllotaxisRoles.ReservoirPlace)[place];
        return model.Held(kind).Min(plot => OnTheGround(plot).DistanceTo(new Point(middle.EastMetres, middle.NorthMetres)));
    }

    // More bays than the site holds cover all the ground that is free. A reservoir is 40 m in radius.
    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public async Task No_plot_comes_nearer_to_the_studys_own_reservoir_than_the_distance_it_states(double clearanceMetres)
    {
        var model = AVillage();
        model.Inputs["reservoirToBuiltLandMetres"] = clearanceMetres;
        model.AddGreenhouses("Greenhouse", bays: 1000);

        await VillageStepTests.RunAsync(model);

        MetresToThePlace(model, 0, PhyllotaxisRoles.GreenhousePlot).Should().BeInRange(40 + clearanceMetres - 0.02, 200);
    }

    // The homes take 80 of the site's 110 hectares, far more than the circle the study counts for its built land, and every corner is within the walk.
    private static ModelOfAStudy AVillageOverTheWholeSite()
    {
        var model = new ModelOfAStudy();
        model.Inputs["longestWalkToAMosqueOrSoukMetres"] = 1000;
        model.AddHomes("Townhome", homes: 4000, plots: 4000, plotSquareMetres: 200);
        return model;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public async Task A_village_that_grows_past_its_circle_goes_round_the_studys_own_reservoir(double clearanceMetres)
    {
        var model = AVillageOverTheWholeSite();
        model.Inputs["reservoirToBuiltLandMetres"] = clearanceMetres;

        await VillageStepTests.RunAsync(model);

        MetresToThePlace(model, 0, PhyllotaxisRoles.HomePlot).Should().BeInRange(40 + clearanceMetres - 0.02, 250);
    }

    [Fact]
    public async Task Homes_stand_on_a_place_that_no_reservoir_of_the_study_stands_on()
    {
        var model = AVillageOverTheWholeSite();

        await VillageStepTests.RunAsync(model);

        Enumerable.Range(1, model.Places(PhyllotaxisRoles.ReservoirPlace).Count - 1)
            .Min(place => MetresToThePlace(model, place, PhyllotaxisRoles.HomePlot)).Should().BeLessThan(40);
    }

    [Fact]
    public async Task A_plant_larger_than_the_free_ground_is_named_with_the_reason()
    {
        var model = AVillage();
        model.Inputs["utilitiesLandHectares"] = 90;

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.UtilitiesPlot).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlotFor).Should().Equal("utilitiesPlot");
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown", "technicalPlotDoesNotFit");
    }

    // The yard stands too far from the homes to touch a street, and a lane wider than the site fits nowhere.
    [Fact]
    public async Task A_plant_that_no_lane_can_reach_is_named_with_the_reason()
    {
        var model = AVillage();
        model.Inputs["wasteSortingYardLandHectares"] = 0.1;
        model.Inputs["accessLaneWidthMetres"] = 2000;

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.WasteSortingYardPlot).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlotFor).Should().Equal("wasteSortingYardPlot");
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown", "technicalPlotWithoutAWay");
    }

    [Fact]
    public async Task What_no_longer_lacks_a_plot_is_no_longer_named()
    {
        var model = AVillage();
        model.Inputs["utilitiesLandHectares"] = 90;
        await VillageStepTests.RunAsync(model);

        model.Inputs["utilitiesLandHectares"] = 0.2;
        await VillageStepTests.RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlotFor).Should().BeEmpty();
        model.Held(PhyllotaxisRoles.UtilitiesPlot).Should().ContainSingle();
    }

    [Fact]
    public async Task A_food_building_takes_its_share_of_the_food_land_and_at_most_the_largest_plot()
    {
        var model = AVillage();
        var storage = model.AddFoodBuilding("FoodStorage", landSquareMetres: 50_000);
        var processing = model.AddFoodBuilding("FoodProcessing", landSquareMetres: 3000);
        model.AddFoodBuilding("VerticalFarm", landSquareMetres: 0);

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.FoodBuildingPlot).Should().HaveCount(2);
        LandOf(PlotFor(model, PhyllotaxisRoles.FoodBuildingPlot, storage)).Should().BeApproximately(20_000, 1e-6);
        LandOf(PlotFor(model, PhyllotaxisRoles.FoodBuildingPlot, processing)).Should().BeApproximately(3000, 1e-6);
    }

    [Fact]
    public async Task A_food_building_without_a_place_is_named()
    {
        var model = AVillage();
        model.Inputs["foodBuildingLargestPlotHectares"] = 90;
        model.AddFoodBuilding("FoodStorage", landSquareMetres: 900_000);

        await VillageStepTests.RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlotFor).Should().Equal("Willow Bend FoodStorage");
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown", "foodBuildingDoesNotFit");
    }

    [Fact]
    public async Task Greenhouse_bays_are_numbered_for_each_way_of_growing()
    {
        var model = AVillage();
        var greenhouse = model.AddGreenhouses("Greenhouse", bays: 4);
        var hydroponics = model.AddGreenhouses("Hydroponics", bays: 2);

        await VillageStepTests.RunAsync(model);

        IEnumerable<long?> NumbersFor(Guid element) => model.Held(PhyllotaxisRoles.GreenhousePlot)
            .Where(plot => model.Along(plot.Id, PhyllotaxisRoles.PlotFor).Contains(element)).Select(plot => plot.StatedWholeNumber("number"));
        NumbersFor(greenhouse).Should().BeEquivalentTo(new long?[] { 1, 2, 3, 4 });
        NumbersFor(hydroponics).Should().BeEquivalentTo(new long?[] { 1, 2 });
        model.Held(PhyllotaxisRoles.GreenhousePlot).Should().OnlyContain(bay => Math.Abs(LandOf(bay) - 32 * 96) < 1e-6);
    }

    [Fact]
    public async Task More_bays_than_the_site_holds_are_drawn_as_far_as_they_fit_and_said_not_to_fit()
    {
        var model = AVillage();
        model.AddGreenhouses("Greenhouse", bays: 1000);

        await VillageStepTests.RunAsync(model);

        model.Held(PhyllotaxisRoles.GreenhousePlot).Count.Should().BeInRange(50, 400);
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("entrancesNotKnown", "greenhousesDoNotFit");
    }

    [Fact]
    public async Task No_wind_turbine_stands_in_a_greenhouse()
    {
        var model = AVillage();
        model.Inputs["windTurbinePlacesShown"] = 20;
        model.AddGreenhouses("Greenhouse", bays: 1000);

        await VillageStepTests.RunAsync(model);

        var bays = model.Held(PhyllotaxisRoles.GreenhousePlot).Select(OnTheGround).ToList();
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().NotBeEmpty()
            .And.OnlyContain(turbine => bays.All(bay => bay.DistanceTo(new Point(turbine.EastMetres, turbine.NorthMetres)) > 0));
    }

    private static ModelOfAStudy AVillageWithAWindTurbineAtEveryFreeGridPoint()
    {
        var model = AVillage();
        model.Inputs["windTurbineRotorDiameterMetres"] = 1;
        model.Inputs["energyPlaceSmallestSpacingMetres"] = 1;
        model.Inputs["windTurbinePlacesShown"] = 1000;
        return model;
    }

    private static async Task<IReadOnlyList<double>> MetresFromEachWindTurbineToTheNearest(Role plotKind, ModelOfAStudy model)
    {
        await VillageStepTests.RunAsync(model);

        var plots = model.Held(plotKind).Select(OnTheGround).ToList();
        plots.Should().NotBeEmpty();
        return [.. model.Places(PhyllotaxisRoles.WindTurbinePlace).Select(place => new Point(place.EastMetres, place.NorthMetres))
            .Select(turbine => plots.Min(plot => plot.DistanceTo(turbine)))];
    }

    private static Role AddAPlot(ModelOfAStudy model, string what)
    {
        switch (what)
        {
            case "greenhouse":
                model.AddGreenhouses("Greenhouse", bays: 3);
                return PhyllotaxisRoles.GreenhousePlot;
            case "food building":
                model.AddFoodBuilding("FoodStorage", 2000);
                return PhyllotaxisRoles.FoodBuildingPlot;
            case "plant":
                model.AddTechnical("GreyWaterReuse", 1000);
                return PhyllotaxisRoles.TechnicalPlot;
            case "fog mesh":
                model.AddTechnical("FogCollection", 1000, PhyllotaxisRoles.HighGroundFacility);
                return PhyllotaxisRoles.TechnicalPlot;
            case "waste sorting yard":
                model.Inputs["wasteSortingYardLandHectares"] = 0.1;
                return PhyllotaxisRoles.WasteSortingYardPlot;
            case "utilities":
                model.Inputs["utilitiesLandHectares"] = 0.1;
                return PhyllotaxisRoles.UtilitiesPlot;
            case "storm water basin":
                model.Inputs["stormWaterBasinLandHectares"] = 0.3;
                return PhyllotaxisRoles.StormWaterBasinPlot;
            case "mobility hub":
                model.Inputs["mobilityHubs"] = 1;
                model.Inputs["parkingFloorSquareMetres"] = 6000;
                model.MarkAnEntrance(1, 455, -25);
                return PhyllotaxisRoles.MobilityHubPlot;
            case "village square":
                model.Inputs["villageSquareLandSquareMetres"] = 1800;
                return PhyllotaxisRoles.ServicePlot;
            case "hotel":
                model.AddService("Hotel", PhyllotaxisRoles.InTheCore, plots: 1, landSquareMetres: 2000);
                return PhyllotaxisRoles.ServicePlot;
            case "sport ground":
                model.AddService("SportAndRecreation", PhyllotaxisRoles.OutsideTheCore, plots: 1, landSquareMetres: 5000);
                return PhyllotaxisRoles.ServicePlot;
            case "park":
                model.AddService(PhyllotaxisRoles.Park, PhyllotaxisRoles.InTheCore, plots: 1, landSquareMetres: 3000);
                return PhyllotaxisRoles.ServicePlot;
            case "playground":
                model.AddService(PhyllotaxisRoles.Playground, PhyllotaxisRoles.InTheCore, plots: 1, landSquareMetres: 1000);
                return PhyllotaxisRoles.ServicePlot;
            default: throw new ArgumentOutOfRangeException(nameof(what), what, null);
        }
    }

    [Theory]
    [InlineData("greenhouse")]
    [InlineData("food building")]
    [InlineData("plant")]
    [InlineData("fog mesh")]
    [InlineData("waste sorting yard")]
    [InlineData("utilities")]
    [InlineData("mobility hub")]
    [InlineData("village square")]
    [InlineData("hotel")]
    [InlineData("sport ground")]
    public async Task No_wind_turbine_stands_nearer_to_a_plot_where_people_work_or_gather_than_the_study_allows(string what)
    {
        var model = AVillageWithAWindTurbineAtEveryFreeGridPoint();
        model.Inputs["windTurbineToWorkplacesMetres"] = 300;

        var metres = await MetresFromEachWindTurbineToTheNearest(AddAPlot(model, what), model);

        metres.Should().NotBeEmpty().And.OnlyContain(distance => distance >= 299.9);
    }

    // The circle keeps 300 m free round the middle of the village, and the residence reaches past the 100 m of built land in it.
    [Fact]
    public async Task No_wind_turbine_stands_nearer_to_a_service_in_which_people_live_than_to_a_home()
    {
        var model = AVillageWithAWindTurbineAtEveryFreeGridPoint();
        model.Inputs["windTurbineToBuiltLandMetres"] = 200;
        model.AddService("ElderlyResidence", PhyllotaxisRoles.OutsideTheCore, plots: 1, landSquareMetres: 10_000, alsoOfKind: PhyllotaxisRoles.LivedInService);

        var metres = await MetresFromEachWindTurbineToTheNearest(PhyllotaxisRoles.ServicePlot, model);

        metres.Should().NotBeEmpty().And.OnlyContain(distance => distance >= 199.9);
    }

    [Theory]
    [InlineData("park")]
    [InlineData("playground")]
    [InlineData("storm water basin")]
    public async Task A_wind_turbine_keeps_no_distance_from_open_land_but_does_not_stand_on_it(string what)
    {
        var model = AVillageWithAWindTurbineAtEveryFreeGridPoint();
        model.Inputs["windTurbineToWorkplacesMetres"] = 300;

        var metres = await MetresFromEachWindTurbineToTheNearest(AddAPlot(model, what), model);

        metres.Min().Should().BeInRange(0.001, 250);
    }

    [Fact]
    public async Task Hubs_plants_and_their_lanes_are_part_of_the_villages_land_and_greenhouses_are_not()
    {
        async Task<double> LandOfTheVillage(ModelOfAStudy model, Action<ModelOfAStudy> change)
        {
            change(model);
            await VillageStepTests.RunAsync(model);
            return model.Thing(model.Study).StatedNumber(PlacesFragment.VillageSquareMetres)!.Value;
        }

        var without = await LandOfTheVillage(AVillage(), _ => { });
        var withoutHubs = await LandOfTheVillage(AVillageWithTwoEntrances().Model, model => model.Inputs["mobilityHubs"] = 0);

        (await LandOfTheVillage(AVillage(), model => model.AddGreenhouses("Greenhouse", bays: 5))).Should().BeApproximately(without, 1e-6);
        (await LandOfTheVillage(AVillageWithTwoEntrances().Model, _ => { })).Should().BeApproximately(withoutHubs + 2 * 2000, 5);
        // The plant stands 300 m from the homes, so its lane is far longer than 50 m.
        (await LandOfTheVillage(AVillage(), model => model.AddTechnical("LivingMachine", 1000, PhyllotaxisRoles.OdorousFacility)))
            .Should().BeGreaterThan(without + 1000 + 8 * 50);
    }

    [Fact]
    public async Task Everything_round_the_village_shares_no_ground_and_a_second_run_writes_only_the_two_times()
    {
        var model = WithEverything();
        await VillageStepTests.RunAsync(model);
        model.Thing(model.Study).StatedWholeNumber(PlacesFragment.OverlappingPlots).Should().Be(0);

        model.ModelTime = ModelOfAStudy.Now.AddMinutes(1);
        await VillageStepTests.RunAsync(model);

        var again = model.Fragments[1];
        var written = again.GetProperty("Things").EnumerateArray().Should().ContainSingle().Subject;
        written.GetProperty("Properties").EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo(PlacesFragment.Stamp, PlacesFragment.LayoutStamp);
        again.GetProperty("Relationships").GetArrayLength().Should().Be(0);
        again.GetProperty("Retractions").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Everything_round_the_village_keeps_the_identifiers_a_copied_project_gave_it()
    {
        var model = WithEverything();
        await VillageStepTests.RunAsync(model);
        model.GiveEveryPlaceANewIdentifierAsAPromotionDoes();
        List<Guid> Held() => [.. PhyllotaxisRoles.Drawn.SelectMany(model.Held).Select(thing => thing.Id)];
        var copied = Held();

        await VillageStepTests.RunAsync(model);

        Held().Should().BeEquivalentTo(copied);
    }

    private static ModelOfAStudy WithEverything()
    {
        var (model, _, _) = AVillageWithTwoEntrances();
        model.AddTechnical("LivingMachine", 1000, PhyllotaxisRoles.OdorousFacility);
        model.AddTechnical("GreyWaterReuse", 1200);
        model.Inputs["utilitiesLandHectares"] = 0.2;
        model.Inputs["stormWaterBasinLandHectares"] = 0.3;
        model.Inputs["wasteSortingYardLandHectares"] = 0.1;
        model.AddFoodBuilding("FoodStorage", 3000);
        model.AddGreenhouses("Greenhouse", bays: 4);
        return model;
    }
}
