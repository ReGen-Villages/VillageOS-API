using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Watershed.Services;
using vos.Service.Watershed.Terrain;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Watershed.Tests;

// The rain falls at 10 mm an hour however long the storm, so the longest storm of 24 hours decides. Of each millimetre 0.6 x 0.85 + 0.4 x 0.15 = 0.57
// runs off the village and 0.2 off the open ground, which leaves 0.37 x 0.24 m x 100,000 m2 x 1.05 = 9,324 m3 to store.
public class StormBasinStepTests
{
    private const double StorageCubicMetres = 9324;
    private const double OpenGroundOutflowCubicMetresPerSecond = 0.2 * 10 * 100_000 / 3.6e6;

    private readonly WatershedModel _model = new(MadeUpBorders.Rectangle(1700, 700));

    public StormBasinStepTests()
    {
        _model.HoldsRunoffVocabulary();
        _model.HoldsADrawnVillage();
    }

    [Fact]
    public async Task The_storage_the_deciding_storm_and_the_open_grounds_flow_are_written_with_the_rain_table_they_rest_on()
    {
        _model.HoldsRainTable(10);

        await RunAsync();

        Figure("stormWaterStorageNeededCubicMetres").Should().BeApproximately(StorageCubicMetres, 1e-6);
        Figure("stormLengthDecidingTheStorageMinutes").Should().Be(1440);
        Figure("openGroundStormOutflowCubicMetresPerSecond").Should().BeApproximately(OpenGroundOutflowCubicMetresPerSecond, 1e-9);
        _model.RainTablesUsed.Should().ContainSingle();
        _model.OnTheStudy("stormBasinWorkedOutAt")!.Value.GetDateTime().ToUniversalTime().Should().Be(WatershedModel.ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task The_storm_the_study_chose_is_the_one_worked_out()
    {
        _model.HoldsRainTable(10);
        _model.States(WatershedModel.Study, "stormReturnPeriodYears", 100);

        await RunAsync();

        Figure("stormWaterStorageNeededCubicMetres").Should().BeApproximately(StorageCubicMetres * 1.25, 1e-6);
    }

    [Fact]
    public async Task The_rain_of_another_storm_does_not_count()
    {
        foreach (var (intensity, _) in _model.HoldsRainTable(10).Where(rain => rain.Storm == WatershedModel.OneInHundredYears))
            _model.States(intensity, "millimetresPerHour", 50);

        await RunAsync();

        Figure("stormWaterStorageNeededCubicMetres").Should().BeApproximately(StorageCubicMetres, 1e-6);
    }

    // Rain that falls harder in a short storm makes the open ground's flow depend on how fast the water runs, and so on the slope.
    [Fact]
    public async Task The_open_grounds_flow_is_that_of_the_slope_and_the_way_the_study_states()
    {
        foreach (var (intensity, _) in _model.HoldsRainTable(100).Where((_, place) => place % 2 == 1)) _model.States(intensity, "millimetresPerHour", 2);

        await RunAsync();

        var expected = StormBasin.Of(
            new(60_000, 40_000, 0.01), new(0.2, 0.85, 0.15, 0.6, 0.05, 0.05, 10, 130, 0.002, 0.003), new(1.4, 1.05, null),
            new(1, new([new(5, 100), new(1440, 2)])));
        Figure("openGroundStormOutflowCubicMetresPerSecond").Should().BeApproximately(expected.OpenGroundOutflowCubicMetresPerSecond, 1e-9);
        Figure("stormWaterStorageNeededCubicMetres").Should().BeApproximately(expected.StorageCubicMetres, 1e-6);
    }

    [Fact]
    public async Task A_stated_largest_outflow_takes_the_place_of_the_open_grounds()
    {
        _model.HoldsRainTable(10);
        _model.States(WatershedModel.Study, "statedLargestStormOutflowCubicMetresPerSecond", 0);

        await RunAsync();

        Figure("stormWaterStorageNeededCubicMetres").Should().BeApproximately(0.57 * 0.24 * 100_000 * 1.05, 1e-6);
        Figure("openGroundStormOutflowCubicMetresPerSecond").Should().BeApproximately(OpenGroundOutflowCubicMetresPerSecond, 1e-9);
    }

    [Fact]
    public async Task A_storm_the_rain_table_does_not_hold_leaves_the_storage_unknown_and_the_table_named()
    {
        _model.HoldsRainTable(10);
        _model.States(WatershedModel.Study, "stormReturnPeriodYears", 25);

        await RunAsync();

        _model.OnTheStudy("stormWaterStorageNeededCubicMetres").Should().BeNull();
        _model.RainTablesUsed.Should().ContainSingle();
        _model.OnTheStudy("stormBasinWorkedOutAt").Should().NotBeNull();
    }

    [Fact]
    public async Task Without_a_rain_table_the_storage_is_unknown_and_the_run_is_done()
    {
        await RunAsync();

        _model.OnTheStudy("stormWaterStorageNeededCubicMetres").Should().BeNull();
        _model.RainTablesUsed.Should().BeEmpty();
        _model.OnTheStudy("stormBasinWorkedOutAt").Should().NotBeNull();
    }

    [Theory]
    [InlineData("landDrainingToTheStormBasinSquareMetres")]
    [InlineData("roofAndPavingDrainingToTheStormBasinSquareMetres")]
    [InlineData("stormReturnPeriodYears")]
    [InlineData("openGroundRunoffCoefficient")]
    public async Task An_input_that_is_not_known_leaves_the_storage_unknown(string missing)
    {
        _model.HoldsRainTable(10);
        _model.Unstates(WatershedModel.Study, missing);

        await RunAsync();

        _model.OnTheStudy("stormWaterStorageNeededCubicMetres").Should().BeNull();
    }

    [Fact]
    public async Task A_second_run_that_finds_the_same_writes_only_what_differs()
    {
        _model.HoldsRainTable(10);
        await RunAsync();
        _model.States(WatershedModel.Study, "stormStorageOversizeFactor", 1);

        await RunAsync();

        var second = _model.Fragments[^1];
        second.GetProperty("Things").EnumerateArray().Single().GetProperty("Properties").EnumerateObject().Select(property => property.Name)
            .Should().Equal("stormWaterStorageNeededCubicMetres");
        second.GetProperty("Relationships").GetArrayLength().Should().Be(0);
        second.GetProperty("Retractions").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Once_the_village_is_gone_the_figures_the_time_and_the_table_are_taken_back()
    {
        _model.HoldsRainTable(10);
        await RunAsync();
        _model.Unstates(WatershedModel.Study, "layoutWorkedOutAt");

        await RunAsync();

        foreach (var property in new[]
                 {
                     "stormWaterStorageNeededCubicMetres", "stormLengthDecidingTheStorageMinutes", "openGroundStormOutflowCubicMetresPerSecond",
                     "stormBasinWorkedOutAt",
                 })
            _model.OnTheStudy(property).Should().BeNull(property);
        _model.RainTablesUsed.Should().BeEmpty();
    }

    [Fact]
    public async Task The_basin_step_asks_for_no_heights_and_leaves_the_ground_as_it_is()
    {
        _model.HoldsRainTable(10);

        await RunAsync();

        _model.HeightCalls.Should().Be(0);
        _model.Observed.Should().BeEmpty();
        _model.OnTheStudy(WatershedNode.StampProperty).Should().BeNull();
    }

    [Fact]
    public async Task A_model_clock_that_cannot_be_read_can_be_tried_again_and_nothing_is_written()
    {
        _model.TimeStatus = HttpStatusCode.ServiceUnavailable;

        var response = await AnswerAsync(WatershedNode.Basin);

        (response.Result, response.Retry is not null).Should().Be((NodeResponse.Failed, true));
        _model.Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_step_Watershed_does_not_have_is_refused_by_name()
    {
        var response = await AnswerAsync("weather");

        response.Result.Should().Be(NodeResponse.Failed);
        response.Error.Should().Contain("'weather'").And.Contain(WatershedNode.Ground).And.Contain(WatershedNode.Basin);
    }

    [Theory]
    [InlineData(WatershedNode.Ground, true)]
    [InlineData(WatershedNode.Basin, true)]
    [InlineData("weather", false)]
    public void Each_step_tells_its_ports(string step, bool isOne) => (Node().PortsOfStep(step) is not null).Should().Be(isOne);

    private double Figure(string property) => _model.OnTheStudy(property)!.Value.GetDouble();

    private async Task RunAsync()
    {
        var response = await AnswerAsync(WatershedNode.Basin);
        response.Result.Should().Be(NodeResponse.Succeeded, response.Error);
    }

    private Task<NodeResponse> AnswerAsync(string step) => Node().HandleNodeAsync(
        JsonSerializer.SerializeToElement(new
        {
            runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), @params = new { step }, inputs = new { subject = WatershedModel.Study },
        }),
        PassedOnRequestDeadline.None(CancellationToken.None));

    private WatershedNode Node()
    {
        var factory = new PerCallHttpClientFactory(new MockHttpMessageHandler(_model.Answer));
        var clock = new ClockThatWaitsNoTime();
        var heights = new GroundHeightReader(factory, NullLogger<GroundHeightReader>.Instance, "http://localhost:7243", clock, new LaunchToken("svc-jwt"));
        return new(factory, NullLogger<WatershedNode>.Instance, "http://localhost:7243", heights, new LandCoverReader(factory), clock, new LaunchToken("svc-jwt"));
    }
}
