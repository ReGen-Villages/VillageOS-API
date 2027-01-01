using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Ecotone.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Ecotone.Tests;

public class InfrastructureStepTests
{
    private const double ToTheCentimetre = 0.01;

    private readonly ModelOfADrawnVillage _model = new();

    // Two homes lie 100 m from the entrance, one lies 300 m along the main street and 150 m up the side street.
    [Fact]
    public async Task The_ways_of_fire_engines_are_measured_along_the_drawn_streets()
    {
        await RunAsync();

        _model.Figure("homesReachedByFireEngines").Should().Be(3);
        _model.Figure("meanRouteFromAnEntranceMetres").Should().BeApproximately(650 / 3.0, ToTheCentimetre);
        _model.Figure("longestRouteFromAnEntranceMetres").Should().BeApproximately(450, ToTheCentimetre);
        _model.Figure("longestRouteFromTheFireStationMetres").Should().BeApproximately(400, ToTheCentimetre);
        _model.Figure("entrancesJoinedToTheStreets").Should().Be(1);
        _model.Figure("homesDependingOnOneEntrance").Should().Be(3);
        _model.Figure("homesCutOffByTheStorm").Should().Be(0);
        _model.Instant("infrastructureCheckedAt").Should().Be(ModelOfADrawnVillage.Now.UtcDateTime);
    }

    [Fact]
    public async Task Homes_on_a_street_narrower_than_the_lane_are_named_and_a_wider_lane_a_person_states_counts()
    {
        _model.Inputs["statedEmergencyClearLaneWidthMetres"] = 9;

        await RunAsync();

        _model.Along(_model.Study, EcotoneRoles.NotReachedByFireEngines).Should().Equal(_model.OneHome);
        _model.Figure("homesReachedByFireEngines").Should().Be(2);
    }

    [Fact]
    public async Task A_stated_lane_below_the_rule_does_not_open_a_narrow_street()
    {
        _model.Inputs["narrowestFireLaneMetres"] = 9;
        _model.Inputs["statedEmergencyClearLaneWidthMetres"] = 4;

        await RunAsync();

        _model.Figure("homesReachedByFireEngines").Should().Be(2);
    }

    [Fact]
    public async Task Water_flowing_over_the_side_street_cuts_its_home_off()
    {
        _model.SetGrid("runoffClassOneInHundredBuiltOverGrid", (column, row) => column == 8 && row is 11 or 12 ? 2 : 0);

        await RunAsync();

        _model.Figure("homesCutOffByTheStorm").Should().Be(1);
        _model.Figure("streetToRaiseAboveTheStormMetres").Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Hydrants_and_fire_water_follow_the_tables_of_the_country_the_site_lies_in()
    {
        await RunAsync();

        _model.Figure("fireFlowLitresPerSecond").Should().Be(50);
        _model.Figure("fireFlowHours").Should().Be(1);
        _model.Figure("buildingsWithoutAKnownFloorArea").Should().Be(1, "the park is no building and the fire station states no floor area");
        _model.Held(EcotoneRoles.FireHydrant).Should().ContainSingle();
        _model.Figure("longestDistanceToAHydrantMetres").Should().BeApproximately(250, ToTheCentimetre);
    }

    [Theory]
    [InlineData("streetInsideBlocksWidthMetres")]
    [InlineData("narrowestFireLaneAtHydrantsMetres")]
    public async Task No_hydrant_stands_where_every_street_is_narrower_than_a_street_inside_blocks_or_the_lane_beside_a_hydrant(string width)
    {
        _model.Inputs[width] = 12;

        await RunAsync();

        _model.Held(EcotoneRoles.FireHydrant).Should().BeEmpty();
        _model.Figure("hydrantSpacingMetres").Should().Be(500);
    }

    [Fact]
    public async Task A_plant_counts_as_a_building_and_the_storm_water_basin_does_not()
    {
        _model.AddPlot(EcotoneRoles.TechnicalPlot, _model.ElementOf(EcotoneRoles.LivingMachine), 1, 650, 520);
        _model.AddPlot(EcotoneRoles.StormWaterBasinPlot, _model.ElementOf(EcotoneRoles.LivingMachine), 2, 550, 520);

        await RunAsync();

        _model.Figure("buildingsWithoutAKnownFloorArea").Should().Be(2, "the fire station and the plant state no floor area");
    }

    [Fact]
    public async Task The_table_of_the_nearest_place_counts()
    {
        _model.AddAFireFlowTable("Valley", 70);

        await RunAsync();

        _model.Figure("fireFlowLitresPerSecond").Should().Be(70);
    }

    [Fact]
    public async Task A_table_with_a_row_that_leaves_a_figure_out_is_not_read()
    {
        _model.AddAFireFlowRowWithoutAFlow();

        await RunAsync();

        _model.States("fireFlowLitresPerSecond").Should().BeFalse();
    }

    [Fact]
    public async Task Without_a_table_for_the_place_fire_water_is_not_known()
    {
        _model.TakeTheFireFlowTableAway();

        await RunAsync();

        _model.States("fireFlowLitresPerSecond").Should().BeFalse();
        _model.States("hydrantSpacingMetres").Should().BeFalse();
        _model.Held(EcotoneRoles.FireHydrant).Should().BeEmpty();
        _model.Figure("homesReachedByFireEngines").Should().Be(3);
    }

    [Fact]
    public async Task The_study_names_each_table_the_checks_read()
    {
        await RunAsync();

        _model.Along(_model.Study, EcotoneRoles.UsesTable).Should()
            .BeEquivalentTo([_model.FireFlowTable, _model.HydrantSpacingTable, _model.SewerPipeSizeTable]);
    }

    [Fact]
    public async Task A_run_that_reads_another_table_lets_go_of_the_one_before()
    {
        await RunAsync();
        var nearer = _model.AddAFireFlowTable("Valley", 70);

        await RunAsync();

        _model.Along(_model.Study, EcotoneRoles.UsesTable).Should().BeEquivalentTo([nearer, _model.HydrantSpacingTable, _model.SewerPipeSizeTable]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_table_that_does_not_apply_or_leaves_a_figure_out_is_not_named(bool leavesAFigureOut)
    {
        await RunAsync();
        if (leavesAFigureOut) _model.AddAFireFlowRowWithoutAFlow();
        else _model.TakeTheFireFlowTableAway();

        await RunAsync();

        _model.Along(_model.Study, EcotoneRoles.UsesTable).Should().BeEquivalentTo([_model.HydrantSpacingTable, _model.SewerPipeSizeTable]);
    }

    [Fact]
    public async Task The_sewer_runs_under_the_streets_to_the_entrance_where_the_public_sewer_takes_it()
    {
        await RunAsync();

        var pipe = _model.Held(EcotoneRoles.SewerPipe).Should().ContainSingle().Subject;
        pipe.StatedNumber("lengthMetres").Should().BeApproximately(450, ToTheCentimetre);
        pipe.StatedValue("line")!.Value.GetProperty("type").GetString().Should().Be("LineString");
        _model.Figure("homesNotJoinedToTheSewer").Should().Be(0);
        _model.Figure("sewerManholes").Should().Be(6);
    }

    // The ground is made to fall to the east, so of the two entrances the second is the lower one.
    [Fact]
    public async Task Of_several_entrances_the_public_sewer_takes_the_water_at_the_lowest()
    {
        _model.SetGrid("terrainHeightGrid", (column, _) => -0.6 * column);
        _model.AddEntrance(2, 700, 500);

        await RunAsync();

        SewerMetres().Should().BeApproximately(650, ToTheCentimetre);
    }

    [Fact]
    public async Task The_villages_own_plant_takes_the_water_before_the_public_sewer_does()
    {
        _model.AddPlot(EcotoneRoles.TechnicalPlot, _model.ElementOf(EcotoneRoles.LivingMachine), 1, 650, 520);

        await RunAsync();

        SewerMetres().Should().BeApproximately(600, ToTheCentimetre);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(100_000, false)]
    public async Task A_pipe_says_whether_the_largest_size_carries_its_peak_flow(double peopleInAHome, bool carries)
    {
        _model.Inputs["householdSize"] = peopleInAHome;

        await RunAsync();

        _model.Held(EcotoneRoles.SewerPipe).Should().ContainSingle().Subject.StatedValue("carriesItsPeakFlow")!.Value.GetBoolean().Should().Be(carries);
    }

    [Fact]
    public async Task A_village_without_the_public_sewer_or_a_plant_of_its_own_gets_no_sewer()
    {
        _model.Include(_model.Sewer, false);

        await RunAsync();

        _model.Held(EcotoneRoles.SewerPipe).Should().BeEmpty();
        _model.States("sewerManholes").Should().BeFalse();
    }

    [Fact]
    public async Task Each_sensor_has_its_kind_and_joins_a_gateway()
    {
        await RunAsync();

        var gateways = _model.Held(EcotoneRoles.SensorGateway).Select(gateway => gateway.Id).ToList();
        var devices = _model.Held(EcotoneRoles.SensorDevice);
        gateways.Should().NotBeEmpty();
        devices.Should().NotBeEmpty();
        foreach (var device in devices)
        {
            _model.Along(device.Id, EcotoneRoles.DeviceKind).Should().Equal(_model.Bound(EcotoneRoles.WeatherStation));
            gateways.Should().Contain(_model.Along(device.Id, EcotoneRoles.JoinsGateway).Should().ContainSingle().Subject);
        }

        _model.Figure("sensorPlacesWithoutFreeGround").Should().Be(0);
    }

    [Theory]
    [InlineData("footprintSquareMetresPerHome")]
    [InlineData("fullLevels")]
    public async Task The_sky_is_unknown_while_a_home_has_no_known_footprint_or_height(string figure)
    {
        _model.ForgetOfTheHomes(figure);

        (await RunAsync()).Result.Should().Be(NodeResponse.Succeeded);

        _model.States("skySeenFromTheStreetsShare").Should().BeFalse();
        _model.Figure("homesReachedByFireEngines").Should().Be(3);
    }

    [Fact]
    public async Task Each_kind_of_device_is_placed_as_often_as_the_study_needs_it_and_every_reservoir_has_a_sensor()
    {
        _model.Include(_model.ElementOf(EcotoneRoles.WaterSensors), true);
        _model.Inputs["soilMoistureSensorsNeeded"] = 5;
        _model.Inputs["irrigationValveControllersNeeded"] = 3;
        _model.Inputs["wellPumpControllersNeeded"] = 2;
        _model.AddReservoir(300, 300);

        await RunAsync();

        DevicesOf(EcotoneRoles.SoilMoistureSensor).Should().Be(5);
        DevicesOf(EcotoneRoles.IrrigationValveController).Should().Be(3);
        DevicesOf(EcotoneRoles.WellPumpController).Should().Be(2);
        DevicesOf(EcotoneRoles.ReservoirLevelSensor).Should().Be(1);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    public async Task The_first_turbine_places_have_a_monitor_for_as_many_as_the_study_needs(int needed, int monitors)
    {
        foreach (var east in new[] { 700, 750, 800 }) _model.AddWindTurbine(east, 700);
        _model.Inputs["turbineMonitorsNeeded"] = needed;

        await RunAsync();

        DevicesOf(EcotoneRoles.TurbineMonitor).Should().Be(monitors);
    }

    [Theory]
    [InlineData("soilMoistureSensorsNeeded")]
    [InlineData("irrigationValveControllersNeeded")]
    [InlineData("wellPumpControllersNeeded")]
    [InlineData("turbineMonitorsNeeded")]
    public async Task No_sensor_network_is_worked_out_while_a_number_of_devices_is_unknown(string number)
    {
        _model.Inputs[number] = null;

        (await RunAsync()).Result.Should().Be(NodeResponse.Succeeded);

        _model.States("sensorDevicesWithoutAGateway").Should().BeFalse();
        _model.Held(EcotoneRoles.SensorDevice).Should().BeEmpty();
    }

    [Fact]
    public async Task The_sky_and_the_wildfire_ring_are_written_with_the_ring_as_a_shape()
    {
        await RunAsync();

        _model.Figure("skySeenFromTheStreetsShare").Should().BeInRange(0.5, 1);
        _model.Figure("wildfireRingHectares").Should().BeGreaterThan(0);
        _model.Figure("wildfireRingOutsideTheSiteHectares").Should().BeApproximately(0, 1e-6);
        _model.States("wildfireRing").Should().BeTrue();
    }

    [Theory]
    [InlineData("householdSize", "sewerManholes")]
    [InlineData("narrowestFireLaneMetres", "homesReachedByFireEngines")]
    [InlineData("longestDeadEndWithoutTurnaroundMetres", "homesBehindOneStreet")]
    [InlineData("builtLandWithGreenhousesRadiusMetres", "sensorCableMetres")]
    [InlineData("wildfireRingMetres", "wildfireRing")]
    public async Task A_missing_input_leaves_the_figure_of_its_own_check_unknown(string input, string figure)
    {
        _model.Inputs[input] = null;

        (await RunAsync()).Result.Should().Be(NodeResponse.Succeeded);

        _model.States(figure).Should().BeFalse();
        _model.States("fireFlowLitresPerSecond").Should().BeTrue();
    }

    [Fact]
    public async Task Without_an_entrance_no_home_is_called_out_of_reach()
    {
        _model.LetGo(_model.Entrance);

        await RunAsync();

        _model.States("homesReachedByFireEngines").Should().BeFalse();
        _model.Along(_model.Study, EcotoneRoles.NotReachedByFireEngines).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_run_on_the_same_village_writes_only_its_time_also_in_a_promoted_project(bool promoted)
    {
        await RunAsync();
        if (promoted) _model.GiveEveryDrawnThingANewIdentifierAsAPromotionDoes();
        _model.Fragments.Clear();
        await RunAsync();

        var fragment = _model.Fragments.Should().ContainSingle().Subject;
        fragment.GetProperty("Relationships").GetArrayLength().Should().Be(0);
        fragment.GetProperty("Retractions").GetArrayLength().Should().Be(0);
        fragment.GetProperty("Things").EnumerateArray().SelectMany(thing => thing.GetProperty("Properties").EnumerateObject()).Select(property => property.Name)
            .Should().BeSubsetOf(["infrastructureCheckedAt"]);
    }

    [Fact]
    public async Task Without_a_village_every_figure_and_everything_drawn_is_taken_back()
    {
        await RunAsync();
        _model.TakeTheVillageAway();

        await RunAsync();

        foreach (var kind in EcotoneRoles.Drawn) _model.Held(kind).Should().BeEmpty();
        _model.Along(_model.Study, EcotoneRoles.UsesTable).Should().BeEmpty();
        foreach (var figure in new[] { "infrastructureCheckedAt", "homesReachedByFireEngines", "sewerManholes", "sensorCableMetres", "wildfireRing" })
            _model.States(figure).Should().BeFalse(figure);
    }

    [Fact]
    public async Task Without_the_models_clock_the_run_is_tried_again_and_writes_nothing()
    {
        _model.AnswersTheModelClock = false;

        (await RunAsync()).Retry.Should().NotBeNull();

        _model.Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_model_that_declares_no_hydrant_is_named_as_the_reason_and_nothing_is_written()
    {
        _model.Undeclare(EcotoneRoles.FireHydrant);

        (await RunAsync()).Result.Should().NotBe(NodeResponse.Succeeded);

        _model.Fragments.Should().BeEmpty();
    }

    private double SewerMetres() => _model.Held(EcotoneRoles.SewerPipe).Sum(pipe => pipe.StatedNumber("lengthMetres")!.Value);

    private int DevicesOf(Role kind) =>
        _model.Held(EcotoneRoles.SensorDevice).Count(device => _model.Along(device.Id, EcotoneRoles.DeviceKind).Contains(_model.Bound(kind)));

    private Task<NodeResponse> RunAsync()
    {
        var node = new EcotoneNode(
            new PerCallHttpClientFactory(new MockHttpMessageHandler(_model.Answer)), NullLogger<EcotoneNode>.Instance, "http://localhost:7243", new LaunchToken("svc-jwt"));
        var envelope = JsonSerializer.SerializeToElement(new { runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), inputs = new { subject = _model.Study } });
        return node.HandleNodeAsync(envelope, PassedOnRequestDeadline.None(CancellationToken.None));
    }
}
