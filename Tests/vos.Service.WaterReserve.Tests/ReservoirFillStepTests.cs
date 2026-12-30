using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.WaterReserve.Services;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.WaterReserve.Tests;

public class ReservoirFillStepTests
{
    private static readonly Guid Study = Guid.Parse("86540000-0000-0000-0000-000000000001");
    private static readonly Guid Site = Guid.Parse("86540000-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset ModelNow = new(2027, 9, 20, 8, 0, 0, TimeSpan.Zero);

    private const double RunoffOnShapedLand = 61.0003;

    private sealed class Broker
    {
        private static readonly Guid Studies = Guid.NewGuid();
        private static readonly Guid Binds = Guid.NewGuid();

        public Dictionary<string, double?> Inputs { get; } = new()
        {
            [ReservoirFillNames.Volume] = 1000,
            [ReservoirFillNames.Evaporation] = 0,
            [ReservoirFillNames.Land] = 0,
            [ReservoirFillNames.LandCurveNumber] = 77,
            [ReservoirFillNames.ShapedCatchment] = 1,
            [ReservoirFillNames.ShapedCatchmentCurveNumber] = 85,
            [ReservoirFillNames.StreetsAndParking] = 0,
            [ReservoirFillNames.StreetDepressionStorage] = 1.5,
            [ReservoirFillNames.CollectionEfficiency] = 1,
            [ReservoirFillNames.Roofs] = 2,
            [ReservoirFillNames.RoofRainCollected] = 80,
            [ReservoirFillNames.RoofRainToReservoirs] = 0,
            [ReservoirFillNames.ImportedWater] = 3650,
            [ReservoirFillNames.SupplyFillYears] = 3,
            [ReservoirFillNames.MostYearsSimulated] = 120,
            [ReservoirFillNames.RainRecordYearsRequested] = 35,
        };

        public IReadOnlyList<Reading> Rain { get; set; } = RainRecords.Readings(2001, 100);
        public bool StudiesASite { get; init; } = true;
        public bool HoldsTheStudy { get; init; } = true;
        public bool AnswersTheModelClock { get; init; } = true;
        public HttpStatusCode FragmentStatus { get; init; } = HttpStatusCode.OK;

        public List<string> Asked { get; } = [];
        public List<JsonElement> Fragments { get; } = [];

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            Asked.Add(path);
            if (path == "/api/time")
                return AnswersTheModelClock ? Json(new { now = ModelNow, rate = 1.0 }) : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (path == "/api/snapshots") return Json(new SnapshotReadResult(1, new SnapshotDocument(1, Things(), Relationships())));
            if (path == $"/api/things/{Study}/properties")
                return Json(Inputs.ToDictionary(input => $"SiteStudy.{input.Key}", input => new { Value = input.Value }));
            if (path == $"/api/things/{Site}/properties")
                return Json(new Dictionary<string, object> { [ReservoirFillNames.UtcOffset] = new { Value = RainRecords.Offset.TotalSeconds } });
            if (path == $"/api/things/{Site}/properties/{ReservoirFillNames.DailyRain}/observations")
                return Json(new { samples = Rain.Select(reading => new { value = reading.Value, observedAt = reading.At }) });
            if (path == "/api/model/fragment")
            {
                Fragments.Add(JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.Clone());
                return new HttpResponseMessage(FragmentStatus) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            }
            throw new InvalidOperationException($"unexpected request to {path}");
        }

        private List<SnapshotThing> Things()
        {
            List<SnapshotThing> things = [Named(LandIntakeRoles.StudiedSite.Id, "studiedSite"), Named(Binds, RoleBindings.BindsPredicateName), Named(Studies, "studies")];
            if (HoldsTheStudy) things.Add(Named(Study, "Willow Bend Site Study"));
            return things;
        }

        private List<SnapshotRelationship> Relationships()
        {
            List<SnapshotRelationship> edges = [Edge(LandIntakeRoles.StudiedSite.Id, Binds, Studies)];
            if (StudiesASite) edges.Add(Edge(Study, Studies, Site));
            return edges;
        }

        private static SnapshotThing Named(Guid id, string name) => new(id, name, false, [], null, [], null);

        private static SnapshotRelationship Edge(Guid subject, Guid predicate, Guid target) => new(Guid.NewGuid(), null, subject, predicate, target, [], null, []);

        private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"),
        };
    }

    [Fact]
    public async Task The_fill_and_the_models_time_are_written_on_the_study_in_one_commit()
    {
        var broker = new Broker();

        var response = await FillAsync(broker);

        response.Result.Should().Be(NodeResponse.Succeeded);
        var written = Written(broker);
        written[ReservoirFillNames.Stamp].GetDateTime().Should().Be(ModelNow.UtcDateTime);
        written[ReservoirFillNames.YieldMean].GetDouble().Should().BeApproximately(10 * RunoffOnShapedLand, 0.01);
        written[ReservoirFillNames.FromRainMedian].GetDouble().Should().BeApproximately(366 / 365.25, 1e-9);
        written[ReservoirFillNames.WithImportMedian].GetDouble().Should().BeApproximately(39 / 365.25, 1e-9,
            "610 m³ falls on the first day and 10 m³ is brought in on each day, so 1,000 m³ is reached on the 39th");
        written[ReservoirFillNames.FirstYear].GetInt64().Should().Be(2001);
    }

    [Fact]
    public async Task The_clock_is_read_before_the_study()
    {
        var broker = new Broker();

        await FillAsync(broker);

        broker.Asked.Should().ContainInOrder("/api/time", "/api/snapshots", $"/api/things/{Study}/properties");
    }

    [Fact]
    public async Task The_share_of_the_roof_rain_sent_to_the_reservoirs_is_read_from_the_study()
    {
        var broker = new Broker { Inputs = { [ReservoirFillNames.RoofRainToReservoirs] = 25 } };

        await FillAsync(broker);

        Written(broker)[ReservoirFillNames.YieldMean].GetDouble()
            .Should().BeApproximately(10 * (RunoffOnShapedLand + 2 * 100 * 0.80 * 0.25), 0.01);
    }

    [Theory]
    [InlineData(ReservoirFillNames.Volume)]
    [InlineData(ReservoirFillNames.Evaporation)]
    [InlineData(ReservoirFillNames.Roofs)]
    [InlineData(ReservoirFillNames.LandCurveNumber)]
    public async Task A_missing_input_takes_the_fill_away_and_still_stamps_the_study(string missing)
    {
        var broker = new Broker { Inputs = { [missing] = null } };

        await FillAsync(broker);

        var written = Written(broker);
        written[ReservoirFillNames.FromRainMedian].ValueKind.Should().Be(JsonValueKind.Null);
        written[ReservoirFillNames.StartsThatNeverFill].ValueKind.Should().Be(JsonValueKind.Null);
        written[ReservoirFillNames.MedianYear].GetDouble().Should().Be(100);
        written[ReservoirFillNames.Stamp].ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task A_missing_import_leaves_the_fill_from_rain()
    {
        var broker = new Broker { Inputs = { [ReservoirFillNames.ImportedWater] = null } };

        await FillAsync(broker);

        Written(broker)[ReservoirFillNames.WithImportMedian].ValueKind.Should().Be(JsonValueKind.Null);
        Written(broker)[ReservoirFillNames.FromRainMedian].ValueKind.Should().Be(JsonValueKind.Number);
    }

    [Fact]
    public async Task A_study_of_no_site_or_without_rain_or_the_years_of_rain_it_asks_for_gets_a_stamp_and_no_figure()
    {
        foreach (var broker in new[]
                 {
                     new Broker { StudiesASite = false }, new Broker { Rain = [] },
                     new Broker { Inputs = { [ReservoirFillNames.RainRecordYearsRequested] = null } },
                 })
        {
            await FillAsync(broker);

            Written(broker).Where(figure => figure.Key != ReservoirFillNames.Stamp)
                .Should().OnlyContain(figure => figure.Value.ValueKind == JsonValueKind.Null);
        }
    }

    [Fact]
    public async Task A_clock_or_a_model_out_of_reach_may_be_tried_again()
    {
        (await FillAsync(new Broker { AnswersTheModelClock = false })).Retry.Should().NotBeNull();
        (await FillAsync(new Broker { FragmentStatus = HttpStatusCode.ServiceUnavailable })).Retry.Should().NotBeNull();
    }

    [Fact]
    public async Task A_study_the_model_does_not_hold_fails_for_good()
    {
        var response = await FillAsync(new Broker { HoldsTheStudy = false });

        response.Result.Should().Be(NodeResponse.Failed);
        response.Retry.Should().BeNull();
        response.Error.Should().Contain(Study.ToString());
    }

    [Fact]
    public async Task A_step_the_service_does_not_have_is_refused_by_name()
    {
        var response = await RunAsync(new Broker(), "drain");

        response.Result.Should().Be(NodeResponse.Failed);
        response.Error.Should().Contain("'drain'").And.Contain("reserve, fill");
    }

    [Fact]
    public async Task Each_step_declares_its_own_ports()
    {
        await using var factory = new WaterReserveWebApplicationFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();

        var fill = await client.GetFromJsonAsync<JsonElement>("/manifest/fill");

        fill.GetProperty("ports").EnumerateArray()
            .Select(port => (port.GetProperty("portName").GetString(), port.GetProperty("direction").GetString()))
            .Should().Equal(("subject", "in"), ("subject", "out"));
        (await client.GetFromJsonAsync<JsonElement>("/manifest/reserve")).GetProperty("ports").GetArrayLength().Should().Be(7);
        (await client.GetAsync("/manifest/drain")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static Task<NodeResponse> FillAsync(Broker broker) => RunAsync(broker, "fill");

    private static Task<NodeResponse> RunAsync(Broker broker, string step)
    {
        var node = new WaterReserveNode(
            new PerCallHttpClientFactory(new MockHttpMessageHandler(broker.Answer)), NullLogger<WaterReserveNode>.Instance,
            "http://localhost:7243", new LaunchToken("svc-jwt"));
        var envelope = JsonSerializer.SerializeToElement(new
        {
            runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), @params = new { step }, inputs = new { subject = Study },
        });
        return node.HandleNodeAsync(envelope, PassedOnRequestDeadline.None(CancellationToken.None));
    }

    private static Dictionary<string, JsonElement> Written(Broker broker)
    {
        var study = broker.Fragments.Should().ContainSingle().Subject.GetProperty("Things").EnumerateArray().Should().ContainSingle().Subject;
        study.GetProperty("Id").GetGuid().Should().Be(Study);
        return study.GetProperty("Properties").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetProperty("value"));
    }
}
