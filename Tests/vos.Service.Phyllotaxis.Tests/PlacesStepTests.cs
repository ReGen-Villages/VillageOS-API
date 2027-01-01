using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phyllotaxis.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phyllotaxis.Tests;

public class PlacesStepTests
{
    private const double Close = 1e-6;
    private const string FlowingWater = "runoffClassOneInHundredBuiltOverGrid";
    private const string StandingWater = "standingWaterOneInHundredBuiltOverGrid";
    private const string TurbinesThatFit = "windTurbinePlacesThatFit";

    [Fact]
    public async Task The_core_is_drawn_in_the_middle_of_level_ground_with_its_height_and_slope()
    {
        var model = new ModelOfAStudy();

        (await RunAsync(model)).Result.Should().Be(NodeResponse.Succeeded);

        var core = model.Places(PhyllotaxisRoles.VillageCore).Should().ContainSingle().Subject;
        core.ToTheMillimetre.Should().Be((500.0, 500.0, 6.0, 1.0));
        core.Number.Should().BeNull();
    }

    // The lowest ground is the western column, 25 m from the border, so each reservoir of 40 m moves a twentieth of the way inwards.
    [Fact]
    public async Task Reservoir_places_are_numbered_from_the_best_and_the_studys_own_reservoir_stands_on_the_first()
    {
        var model = new ModelOfAStudy();

        await RunAsync(model);

        var places = model.Places(PhyllotaxisRoles.ReservoirPlace);
        places.Select(place => place.Number).Should().Equal(1, 2, 3);
        places[0].ToTheMillimetre.Should().Be((25.0, 25.0, 0.6, 1.0));
        places[1].ToTheMillimetre.Should().Be((25.0, 167.5, 0.6, 1.0));
        model.Along(model.Reservoirs[0], PhyllotaxisRoles.StandsOn).Should().Equal(places[0].Id);
    }

    [Fact]
    public async Task Wind_turbines_take_the_highest_ground_four_rotor_diameters_apart()
    {
        var model = new ModelOfAStudy();

        await RunAsync(model);

        var places = model.Places(PhyllotaxisRoles.WindTurbinePlace);
        places.Select(place => place.Number).Should().Equal(1, 2, 3);
        places.Select(place => place.ToTheMillimetre).Should().Equal((1000.0, 0.0, 12.0, 1.0), (1000.0, 500.0, 12.0, 1.0), (1000.0, 1000.0, 12.0, 1.0));
    }

    // Three on the eastern border, two between them 400 m farther west and three 400 m west of those.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    public async Task The_study_is_told_how_many_wind_turbines_have_a_place_whatever_number_it_shows(int shown)
    {
        var model = new ModelOfAStudy { Inputs = { ["windTurbinePlacesShown"] = shown } };

        await RunAsync(model);

        model.Thing(model.Study).StatedWholeNumber(TurbinesThatFit).Should().Be(8);
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().HaveCount(Math.Min(shown, 8));
    }

    [Fact]
    public async Task No_wind_turbine_stands_nearer_to_the_edge_of_the_parcel_than_the_study_allows()
    {
        var model = new ModelOfAStudy { Inputs = { ["windTurbineToParcelEdgeMetres"] = 222, ["windTurbinePlacesShown"] = 10 } };

        await RunAsync(model);

        model.Thing(model.Study).StatedWholeNumber(TurbinesThatFit).Should().Be(4);
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().HaveCount(4).And.OnlyContain(place =>
            place.EastMetres > 197 && place.EastMetres < 803 && place.NorthMetres > 197 && place.NorthMetres < 803);
    }

    [Theory]
    [InlineData("windTurbineToBuiltLandMetres", 1_000)]
    [InlineData("windTurbineToParcelEdgeMetres", 600)]
    public async Task Where_no_wind_turbine_has_a_place_the_study_is_told_nought_and_the_reason(string distance, double metres)
    {
        var model = new ModelOfAStudy { Inputs = { [distance] = metres } };

        await RunAsync(model);

        model.Thing(model.Study).StatedWholeNumber(TurbinesThatFit).Should().Be(0);
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("noWindTurbinePlace");
    }

    [Fact]
    public async Task The_number_of_wind_turbines_with_a_place_is_cleared_when_the_ground_is_not_known_any_more()
    {
        var model = new ModelOfAStudy();
        await RunAsync(model);

        model.TakeAway("terrainHeightGrid");
        await RunAsync(model);

        model.Thing(model.Study).Properties[TurbinesThatFit].Value.ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task An_unknown_wind_is_no_reason_where_no_plant_that_smells_is_wanted()
    {
        var model = new ModelOfAStudy { Inputs = { ["prevailingWindFromDegrees"] = null } };

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().BeEmpty();
    }

    [Fact]
    public async Task Everything_and_the_models_time_are_written_in_one_request_after_the_clock_was_read_first()
    {
        var model = new ModelOfAStudy();

        await RunAsync(model);

        model.Asked.Should().Equal("/api/time", "/api/snapshots", $"/api/things/{model.Study}/properties", "/api/model/fragment");
        model.Thing(model.Study).Properties[PlacesFragment.Stamp].Value.GetDateTime().Should().Be(ModelOfAStudy.Now.UtcDateTime);
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().BeEmpty();
    }

    [Fact]
    public async Task A_second_run_with_nothing_changed_writes_only_the_time()
    {
        var model = new ModelOfAStudy();
        await RunAsync(model);

        model.ModelTime = ModelOfAStudy.Now.AddMinutes(1);
        await RunAsync(model);

        var again = model.Fragments[1];
        var written = again.GetProperty("Things").EnumerateArray().Should().ContainSingle().Subject;
        written.GetProperty("Id").GetGuid().Should().Be(model.Study);
        written.GetProperty("Properties").EnumerateObject().Select(property => property.Name).Should().Equal(PlacesFragment.Stamp);
        again.GetProperty("Relationships").GetArrayLength().Should().Be(0);
        again.GetProperty("Retractions").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task A_place_no_longer_used_is_let_go_and_taken_up_again_later()
    {
        var model = new ModelOfAStudy();
        await RunAsync(model);
        var three = model.Places(PhyllotaxisRoles.WindTurbinePlace);

        model.Inputs["windTurbinePlacesShown"] = 1;
        await RunAsync(model);
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().Equal(three[0]);

        model.Inputs["windTurbinePlacesShown"] = 3;
        await RunAsync(model);
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().Equal(three);
    }

    [Fact]
    public async Task A_reservoir_that_has_no_place_any_more_stands_on_none()
    {
        var model = new ModelOfAStudy();
        await RunAsync(model);

        model.TakeAway("terrainHeightGrid");
        await RunAsync(model);

        PhyllotaxisRoles.Places.Should().OnlyContain(kind => model.Places(kind).Count == 0);
        model.Along(model.Reservoirs[0], PhyllotaxisRoles.StandsOn).Should().BeEmpty();
    }

    [Fact]
    public async Task Places_copied_with_a_project_are_kept_under_the_identifiers_the_copy_gave_them()
    {
        var model = new ModelOfAStudy();
        await RunAsync(model);
        model.GiveEveryPlaceANewIdentifierAsAPromotionDoes();
        var copied = PhyllotaxisRoles.Places.SelectMany(kind => model.Places(kind)).ToList();

        await RunAsync(model);

        PhyllotaxisRoles.Places.SelectMany(kind => model.Places(kind)).Should().Equal(copied);
    }

    [Fact]
    public async Task Each_reservoir_of_a_study_gets_a_place_even_where_the_study_shows_fewer()
    {
        var model = new ModelOfAStudy(reservoirs: 2) { Inputs = { ["reservoirs"] = 2, ["reservoirsSurfaceSquareMetres"] = 2 * Math.PI * 40 * 40, ["reservoirPlacesShown"] = 1 } };

        await RunAsync(model);

        var places = model.Places(PhyllotaxisRoles.ReservoirPlace);
        places.Should().HaveCount(2);
        model.Reservoirs.SelectMany(reservoir => model.Along(reservoir, PhyllotaxisRoles.StandsOn)).Should().Equal(places.Select(place => place.Id));
    }

    public static readonly TheoryData<string, Action<ModelOfAStudy>> OneReason = new()
    {
        { "groundNotKnown", model => model.TakeAway("terrainSlopeGrid") },
        { "villageSizeNotKnown", model => model.Inputs["builtLandRadiusMetres"] = null },
        { "tooFewReservoirPlaces", model => model.Inputs["reservoirsSurfaceSquareMetres"] = Math.PI * 600 * 600 },
    };

    [Theory]
    [MemberData(nameof(OneReason))]
    public async Task What_finds_no_place_says_why(string reason, Action<ModelOfAStudy> change)
    {
        var model = new ModelOfAStudy();
        change(model);

        (await RunAsync(model)).Result.Should().Be(NodeResponse.Succeeded);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal(reason);
    }

    public static readonly TheoryData<string, Action<ModelOfAStudy>, Action<ModelOfAStudy>> MissingAndThenThere = new()
    {
        { "groundNotKnown", model => model.TakeAway("terrainHeightGrid"), model => model.SetGrid("terrainHeightGrid", (column, _) => 0.6 * column) },
        { "villageSizeNotKnown", model => model.Inputs["builtLandRadiusMetres"] = null, model => model.Inputs["builtLandRadiusMetres"] = 100 },
        { "builtLandDoesNotFit", model => model.Inputs["builtLandRadiusMetres"] = 600, model => model.Inputs["builtLandRadiusMetres"] = 100 },
    };

    [Theory]
    [MemberData(nameof(MissingAndThenThere))]
    public async Task A_reason_is_gone_once_its_cause_is_and_both_runs_write_their_time(
        string reason, Action<ModelOfAStudy> takeAway, Action<ModelOfAStudy> giveBack)
    {
        var model = new ModelOfAStudy();
        takeAway(model);
        await RunAsync(model);
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain(reason);
        WorkedOutAt(model).Should().Be(ModelOfAStudy.Now.UtcDateTime);

        giveBack(model);
        model.ModelTime = ModelOfAStudy.Now.AddHours(1);
        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().BeEmpty();
        WorkedOutAt(model).Should().Be(ModelOfAStudy.Now.AddHours(1).UtcDateTime);
    }

    private static DateTime WorkedOutAt(ModelOfAStudy model) => model.Thing(model.Study).Properties[PlacesFragment.Stamp].Value.GetDateTime();

    [Fact]
    public async Task Built_land_wider_than_the_site_is_drawn_and_said_not_to_fit()
    {
        var model = new ModelOfAStudy { Inputs = { ["builtLandRadiusMetres"] = 600 } };

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain("builtLandDoesNotFit");
        model.Places(PhyllotaxisRoles.VillageCore).Should().ContainSingle();
    }

    [Fact]
    public async Task On_a_site_too_steep_everywhere_the_core_is_drawn_at_the_best_place_and_no_turbine_is()
    {
        var model = new ModelOfAStudy();
        model.SetGrid("terrainSlopeGrid", (_, _) => 16);

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("noGentleGroundForTheCore", "noWindTurbinePlace");
        model.Places(PhyllotaxisRoles.VillageCore).Should().ContainSingle();
    }

    [Theory]
    [InlineData(StandingWater, 0.29, false)]
    [InlineData(StandingWater, 0.31, true)]
    [InlineData(FlowingWater, 1, false)]
    [InlineData(FlowingWater, 2, true)]
    public async Task Ground_floods_where_water_is_deeper_than_the_studys_limit_or_runs_in_a_class_it_keeps_off(string grid, double value, bool floods)
    {
        var model = new ModelOfAStudy();
        model.SetGrid(grid, (_, _) => value);

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal(floods
            ? ["noDryGroundForTheCore", "noWindTurbinePlace", "tooFewReservoirPlaces"]
            : Array.Empty<string>());
        model.Places(PhyllotaxisRoles.VillageCore).Should().ContainSingle();
    }

    // Both hollows lie on the eastern border, where the ground is highest: 0.2 m of water in the south and 0.6 m in the middle.
    [Fact]
    public async Task A_shallow_hollow_takes_a_place_and_a_deep_one_only_once_the_studys_limit_is_above_its_water()
    {
        var model = new ModelOfAStudy();
        model.SetGrid(StandingWater, (column, row) => column < 20 ? 0 : row <= 2 ? 0.2 : row is >= 8 and <= 12 ? 0.6 : 0);

        await RunAsync(model);

        var places = model.Places(PhyllotaxisRoles.WindTurbinePlace).Select(place => (place.EastMetres, place.NorthMetres)).ToList();
        places.Should().Contain(place => place.EastMetres > 975 && place.NorthMetres < 125);
        places.Should().NotContain(place => place.EastMetres > 975 && place.NorthMetres > 375 && place.NorthMetres < 625);

        model.Inputs["floodHazardDepthMetres"] = 0.7;
        await RunAsync(model);

        model.Places(PhyllotaxisRoles.WindTurbinePlace).Select(place => place.ToTheMillimetre)
            .Should().Equal((1000.0, 0.0, 12.0, 1.0), (1000.0, 500.0, 12.0, 1.0), (1000.0, 1000.0, 12.0, 1.0));
    }

    [Theory]
    [InlineData(new[] { FlowingWater, StandingWater }, new[] { "flowingStormWater", "standingStormWater" })]
    [InlineData(new[] { FlowingWater }, new[] { "flowingStormWater" })]
    [InlineData(new[] { StandingWater }, new[] { "standingStormWater" })]
    public async Task Without_a_grid_of_storm_water_the_places_are_worked_out_from_the_rest_and_the_study_says_so(string[] missing, string[] notLookedAt)
    {
        var (dry, unknown) = (new ModelOfAStudy(), new ModelOfAStudy());
        foreach (var grid in missing) unknown.TakeAway(grid);

        await RunAsync(dry);
        await RunAsync(unknown);

        foreach (var kind in PhyllotaxisRoles.Places)
            unknown.Places(kind).Select(place => (place.EastMetres, place.NorthMetres)).Should().NotBeEmpty()
                .And.Equal(dry.Places(kind).Select(place => (place.EastMetres, place.NorthMetres)));
        unknown.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().BeEmpty();
        unknown.Words(PhyllotaxisRoles.DidNotLookAt).Should().BeEquivalentTo(
            [.. notLookedAt, "brooks", "groundwaterProtectionZones", "protectedAreas", "unstableGround"]);
    }

    [Theory]
    [InlineData(FlowingWater, StandingWater, 0.31)]
    [InlineData(StandingWater, FlowingWater, 2)]
    public async Task One_grid_of_storm_water_still_keeps_the_ground_it_floods_clear(string missing, string held, double flooding)
    {
        var model = new ModelOfAStudy();
        model.TakeAway(missing);
        model.SetGrid(held, (_, _) => flooding);

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Contain("noDryGroundForTheCore");
    }

    [Theory]
    [InlineData]
    [InlineData(FlowingWater, StandingWater)]
    public async Task No_reservoir_reaches_over_an_area_the_study_keeps_off(params string[] missing)
    {
        var model = new ModelOfAStudy();
        foreach (var grid in missing) model.TakeAway(grid);
        model.ShareALayer(model.ProtectedArea, ModelOfAStudy.Polygon(-25, -25, 160, 1025));

        await RunAsync(model);

        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().HaveCount(3).And.OnlyContain(place => place.EastMetres >= 150 + 40 - Close);
    }

    [Fact]
    public async Task Where_a_protected_area_covers_the_whole_site_the_core_is_still_drawn_and_the_study_says_why_nothing_else_is()
    {
        var model = new ModelOfAStudy();
        model.ShareALayer(model.ProtectedArea, ModelOfAStudy.Polygon(-25, -25, 1025, 1025));

        await RunAsync(model);

        model.Places(PhyllotaxisRoles.VillageCore).Should().ContainSingle();
        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().BeEmpty();
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().BeEmpty();
        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("noDryGroundForTheCore", "noWindTurbinePlace", "tooFewReservoirPlaces");
    }

    // 0.75 ha is three grid points of 0.25 ha; read as hectares, the largest catchment would count as less than one point and score nothing.
    [Fact]
    public async Task The_first_reservoir_goes_where_most_ground_drains_to_with_the_drainage_counted_in_grid_points()
    {
        var model = new ModelOfAStudy();
        model.SetGrid("drainageAreaGrid", (column, row) => column == 2 && row == 10 ? 0.75 : 0.25);

        await RunAsync(model);

        model.Places(PhyllotaxisRoles.ReservoirPlace)[0].ToTheMillimetre.Should().Be((100.0, 500.0, 1.2, 1.0));
    }

    [Fact]
    public async Task More_ground_steeper_than_a_ramp_than_the_studys_percentage_is_not_gentle_even_where_the_mean_slope_is()
    {
        var model = new ModelOfAStudy();
        model.SetGrid("terrainSlopeGrid", (column, row) => (column + row) % 2 == 0 ? 0 : 9);

        await RunAsync(model);

        model.Words(PhyllotaxisRoles.FoundNoPlaceBecause).Should().Equal("noGentleGroundForTheCore");
    }

    // The ground kept clear reaches 50 m and half of a 50 m cell from the line, so it holds the column 55 m away and not the one 105 m away.
    [Fact]
    public async Task A_line_the_study_keeps_off_keeps_the_ground_beside_it_clear()
    {
        var model = new ModelOfAStudy();
        model.ShareALayer(model.ProtectedArea, ModelOfAStudy.Line(1005, -25, 1005, 1025));

        await RunAsync(model);

        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().NotBeEmpty().And.OnlyContain(place => Math.Abs(place.EastMetres - 900) < Close);
    }

    [Fact]
    public async Task A_shape_of_an_area_and_a_line_keeps_both_the_ground_inside_and_the_ground_beside_clear()
    {
        var model = new ModelOfAStudy();
        model.ShareALayer(model.Brook, ModelOfAStudy.Collection(ModelOfAStudy.Polygon(-25, -25, 160, 1025), ModelOfAStudy.Line(1005, -25, 1005, 1025)));

        await RunAsync(model);

        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().HaveCount(3).And.OnlyContain(place => place.EastMetres >= 150 + 40 - Close);
        model.Places(PhyllotaxisRoles.WindTurbinePlace).Should().NotBeEmpty().And.OnlyContain(place => Math.Abs(place.EastMetres - 900) < Close);
        model.Words(PhyllotaxisRoles.DidNotLookAt).Should().NotContain("sharedShapeNotRead");
    }

    [Fact]
    public async Task Ground_that_two_outlines_of_one_shape_both_cover_is_kept_clear()
    {
        var model = new ModelOfAStudy();
        model.ShareALayer(model.ProtectedArea, ModelOfAStudy.Collection(ModelOfAStudy.Polygon(-25, -25, 160, 1025), ModelOfAStudy.Polygon(-25, -25, 120, 1025)));

        await RunAsync(model);

        model.Places(PhyllotaxisRoles.ReservoirPlace).Should().HaveCount(3).And.OnlyContain(place => place.EastMetres >= 150 + 40 - Close);
    }

    [Fact]
    public async Task A_layer_of_a_kind_the_study_does_not_keep_off_changes_no_place()
    {
        var (without, with) = (new ModelOfAStudy(), new ModelOfAStudy());
        with.ShareALayer(with.SewerLine, ModelOfAStudy.Polygon(-25, -25, 1025, 1025));

        await RunAsync(without);
        await RunAsync(with);

        foreach (var kind in PhyllotaxisRoles.Places)
            with.Places(kind).Select(place => (place.EastMetres, place.NorthMetres)).Should().Equal(without.Places(kind).Select(place => (place.EastMetres, place.NorthMetres)));
    }

    [Fact]
    public async Task A_shared_shape_that_is_no_area_and_no_line_keeps_no_ground_clear_and_the_places_are_worked_out()
    {
        var (without, with) = (new ModelOfAStudy(), new ModelOfAStudy());
        with.ShareALayer(with.ProtectedArea, new { type = "Point", coordinates = new[] { 0.0, 0.0 } });

        await RunAsync(without);
        var response = await RunAsync(with);

        response.Result.Should().Be(NodeResponse.Succeeded, response.Error);
        foreach (var kind in PhyllotaxisRoles.Places)
            with.Places(kind).Select(place => (place.EastMetres, place.NorthMetres)).Should().Equal(without.Places(kind).Select(place => (place.EastMetres, place.NorthMetres)));
    }

    public static readonly TheoryData<Func<ModelOfAStudy, Guid>, string[]> StillNotKnownOnceShared = new()
    {
        { model => model.SewerLine, ["brooks", "groundwaterProtectionZones", "protectedAreas", "unstableGround"] },
        { model => model.Brook, ["groundwaterProtectionZones", "protectedAreas", "unstableGround"] },
        { model => model.ProtectedArea, ["brooks", "groundwaterProtectionZones", "unstableGround"] },
        { model => model.GroundwaterZoneA, ["brooks", "protectedAreas", "unstableGround"] },
        { model => model.GroundwaterZoneB, ["brooks", "protectedAreas", "unstableGround"] },
    };

    [Theory]
    [MemberData(nameof(StillNotKnownOnceShared))]
    public async Task Zones_protected_areas_and_brooks_are_each_not_known_until_a_layer_of_that_kind_is_shared(
        Func<ModelOfAStudy, Guid> kind, string[] stillNotKnown)
    {
        var model = new ModelOfAStudy();
        await RunAsync(model);
        model.Words(PhyllotaxisRoles.DidNotLookAt).Should().Equal("brooks", "groundwaterProtectionZones", "protectedAreas", "unstableGround");

        model.ShareALayer(kind(model), ModelOfAStudy.Polygon(0, 0, 10, 10));
        await RunAsync(model);

        model.Words(PhyllotaxisRoles.DidNotLookAt).Should().Equal(stillNotKnown);
    }

    [Fact]
    public async Task A_shared_shape_that_cannot_be_read_is_said_only_where_the_study_keeps_off_its_kind()
    {
        var unreadable = new { type = "Point", coordinates = new[] { 0.0, 0.0 } };
        var (keptOff, notKeptOff) = (new ModelOfAStudy(), new ModelOfAStudy());
        keptOff.ShareALayer(keptOff.ProtectedArea, unreadable);
        keptOff.ShareALayer(keptOff.ProtectedArea, ModelOfAStudy.Polygon(0, 0, 10, 10));
        notKeptOff.ShareALayer(notKeptOff.SewerLine, unreadable);

        await RunAsync(keptOff);
        await RunAsync(notKeptOff);

        keptOff.Words(PhyllotaxisRoles.DidNotLookAt).Should().Contain("sharedShapeNotRead").And.NotContain("protectedAreas");
        notKeptOff.Words(PhyllotaxisRoles.DidNotLookAt).Should().NotContain("sharedShapeNotRead");
    }

    [Fact]
    public async Task A_clock_or_a_model_out_of_reach_may_be_tried_again()
    {
        (await RunAsync(new ModelOfAStudy { AnswersTheModelClock = false })).Retry.Should().NotBeNull();
        (await RunAsync(new ModelOfAStudy { FragmentStatus = HttpStatusCode.ServiceUnavailable })).Retry.Should().NotBeNull();
    }

    [Fact]
    public async Task A_study_or_a_role_the_model_does_not_hold_fails_for_good_and_is_named()
    {
        var model = new ModelOfAStudy();
        var unknown = Guid.NewGuid();
        var noStudy = await RunAsync(model, unknown);
        model.Undeclare(PhyllotaxisRoles.StandsOn);
        var noRole = await RunAsync(model);

        noStudy.Error.Should().Contain(unknown.ToString());
        noRole.Error.Should().Contain("standsOn");
        noStudy.Retry.Should().BeNull();
        noRole.Retry.Should().BeNull();
        model.Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_placement_number_the_study_does_not_hold_fails_by_name()
    {
        var model = new ModelOfAStudy();
        model.Inputs.Remove("reservoirPlaceDrainageWeight");

        var response = await RunAsync(model);

        response.Result.Should().Be(NodeResponse.Failed);
        response.Error.Should().Contain("reservoirPlaceDrainageWeight");
    }

    [Fact]
    public void Plots_let_go_are_asked_for_from_the_element_they_are_a_plot_for() =>
        PlacementReading.Selector(Guid.NewGuid()).Traverse!.Should()
            .Contain(rule => rule.PredicateRole == PhyllotaxisRoles.PlotFor.Id && rule.Direction == "incoming");

    private static Task<NodeResponse> RunAsync(ModelOfAStudy model, Guid? study = null)
    {
        var node = new PhyllotaxisNode(
            new PerCallHttpClientFactory(new MockHttpMessageHandler(model.Answer)), NullLogger<PhyllotaxisNode>.Instance,
            "http://localhost:7243", new LaunchToken("svc-jwt"));
        var envelope = JsonSerializer.SerializeToElement(new
        {
            runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), inputs = new { subject = study ?? model.Study },
        });
        return node.HandleNodeAsync(envelope, PassedOnRequestDeadline.None(CancellationToken.None));
    }
}
