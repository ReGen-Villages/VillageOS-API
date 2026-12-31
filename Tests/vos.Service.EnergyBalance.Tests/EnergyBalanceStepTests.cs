using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.EnergyBalance.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.EnergyBalance.Tests;

// The sun never shines and the wind always turns a turbine at its rated power, so 1 kW of turbine makes 8,760 kWh a year.
public class EnergyBalanceStepTests
{
    private static readonly Guid Study = Guid.Parse("86570000-0000-0000-0000-000000000001");
    private static readonly Guid Site = Guid.Parse("86570000-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset ModelNow = new(2027, 9, 20, 8, 0, 0, TimeSpan.Zero);

    private sealed class Broker
    {
        private static readonly Guid Binds = Guid.NewGuid();
        private static readonly Guid Is = Guid.NewGuid();
        private static readonly Guid Studies = Guid.NewGuid();
        private static readonly Guid Has = Guid.NewGuid();
        private static readonly Guid DayHourKind = Guid.NewGuid();

        public static readonly IReadOnlyDictionary<Role, Guid> Elements = EnergyBalanceRoles.Elements.ToDictionary(role => role, _ => Guid.NewGuid());
        private static readonly IReadOnlyDictionary<Role, Guid> Kinds = EnergyBalanceRoles.Elements.ToDictionary(role => role, _ => Guid.NewGuid());

        public Dictionary<string, double?> Inputs { get; } = new()
        {
            [EnergyBalanceNames.YearsRequested] = 1,
            [EnergyBalanceNames.RooftopTilt] = 15,
            [EnergyBalanceNames.CropsTilt] = 20,
            [EnergyBalanceNames.DirectNormalCap] = 1400,
            [EnergyBalanceNames.LowestSunCosine] = 0.1,
            [EnergyBalanceNames.GroundReflectance] = 0.3,
            [EnergyBalanceNames.CutIn] = 3,
            [EnergyBalanceNames.RatedSpeed] = 11.4,
            [EnergyBalanceNames.CutOut] = 25,
            [EnergyBalanceNames.ReferenceAirDensity] = 1.225,
            [EnergyBalanceNames.SeaLevelPressure] = 101325,
            [EnergyBalanceNames.PressureScaleHeight] = 8434,
            [EnergyBalanceNames.DryAirGasConstant] = 287.05,
            [EnergyBalanceNames.Demand] = 876_000,
            [EnergyBalanceNames.WindShare] = 100,
            [EnergyBalanceNames.RooftopPart] = 1,
            [EnergyBalanceNames.CropsPart] = 0,
            [EnergyBalanceNames.RoofForPanels] = 1000,
            [EnergyBalanceNames.PanelRatedPower] = 400,
            [EnergyBalanceNames.PanelArea] = 2,
            [EnergyBalanceNames.RooftopCover] = 45,
            [EnergyBalanceNames.CropsCover] = 0.35,
            [EnergyBalanceNames.PerformanceRatio] = 0.75,
            [EnergyBalanceNames.SoilingLoss] = 0,
            [EnergyBalanceNames.TurbineRatedPower] = 200,
            [EnergyBalanceNames.TurbineFootprint] = 0.05,
            [EnergyBalanceNames.TurbineRotor] = 48,
            [EnergyBalanceNames.TurbineSpacing] = 4,
            [EnergyBalanceNames.SmallestTurbineSpacing] = 400,
            [EnergyBalanceNames.Parcel] = 100,
            [EnergyBalanceNames.WindFarmLoss] = 0,
            [EnergyBalanceNames.BatteryAutonomy] = 1,
            [EnergyBalanceNames.BatteryDepthOfDischarge] = 80,
            [EnergyBalanceNames.BatteryRoundTrip] = 80,
            [EnergyBalanceNames.BatteryCycled] = 40,
            [EnergyBalanceNames.BatteryPower] = 1.6,
            [EnergyBalanceNames.BatteryStartingCharge] = 50,
            [EnergyBalanceNames.BatteryFloor] = 30,
            [EnergyBalanceNames.BatteryContainer] = 4,
            [EnergyBalanceNames.Unserved] = 1,
            [EnergyBalanceNames.SmallestOverbuild] = 1,
            [EnergyBalanceNames.LargestOverbuild] = 3,
            [EnergyBalanceNames.Homes] = 100,
            [EnergyBalanceNames.HomesFloorArea] = 10_000,
            [EnergyBalanceNames.HomeElectricity] = 87.6,
            [EnergyBalanceNames.StreetLength] = 1000,
            [EnergyBalanceNames.UrbanLand] = 25,
            [EnergyBalanceNames.HomePowerFactor] = 1,
            [EnergyBalanceNames.CableResistance] = 0.125,
            [EnergyBalanceNames.CableReactance] = 0.07,
            [EnergyBalanceNames.TransformerSize] = 1000,
            [EnergyBalanceNames.TransformerLoadLoss] = 1,
            [EnergyBalanceNames.TransformerShortCircuitVoltage] = 5,
            [EnergyBalanceNames.RingVoltageDrop] = 1,
            [EnergyBalanceNames.VoltageDropAllowed] = 5,
            [EnergyBalanceNames.SubstationArea] = 20,
        };

        public int LastYearOfHistory { get; init; } = 2026;
        public bool StudiesASite { get; init; } = true;
        public bool HoldsTheStudy { get; init; } = true;
        public bool HoldsElements { get; init; } = true;
        public int HoursOfADayStated { get; init; } = 24;
        public Role? RoleTheModelLacks { get; init; }
        public string? SeriesTheSiteLacks { get; init; }
        public bool AnswersTheModelClock { get; init; } = true;
        public HttpStatusCode FragmentStatus { get; init; } = HttpStatusCode.OK;

        public List<string> Asked { get; } = [];
        public List<JsonElement> Fragments { get; } = [];

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            Asked.Add(request.RequestUri.PathAndQuery);
            if (path == "/api/time")
                return AnswersTheModelClock ? Json(new { now = ModelNow, rate = 1.0 }) : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (path == "/api/snapshots") return Json(new SnapshotReadResult(1, new SnapshotDocument(1, Things(), Relationships())));
            if (path == $"/api/things/{Study}/properties")
                return Json(Inputs.ToDictionary(input => $"SiteStudy.{input.Key}", input => new { Value = input.Value }));
            if (path == $"/api/things/{Site}/properties")
                return Json(new Dictionary<string, object>
                {
                    [EnergyBalanceNames.Latitude] = new { Value = 25 }, [EnergyBalanceNames.Longitude] = new { Value = 55 },
                    [EnergyBalanceNames.Elevation] = new { Value = 0 }, [EnergyBalanceNames.UtcOffset] = new { Value = 14_400 },
                });
            if (path.EndsWith("/observations")) return Json(new { samples = Samples(path.Split('/')[^2], request.RequestUri.Query) });
            if (path == "/api/model/fragment")
            {
                Fragments.Add(JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.Clone());
                return new HttpResponseMessage(FragmentStatus) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            }
            throw new InvalidOperationException($"unexpected request to {path}");
        }

        private IEnumerable<object> Samples(string series, string query)
        {
            if (series == SeriesTheSiteLacks) return [];
            var from = query.Length == 0 ? DateTime.MinValue : DateTime.Parse(Uri.UnescapeDataString(query["?from=".Length..])).ToUniversalTime();
            var value = series == EnergyBalanceNames.Wind ? 12.0 : 0.0;
            var first = new DateTime(LastYearOfHistory, 1, 1, 1, 0, 0, DateTimeKind.Utc).AddHours(-4);
            return Enumerable.Range(0, 8760).Select(hour => first.AddHours(hour)).Where(at => at >= from)
                .Select(at => (object)new { value, observedAt = at });
        }

        private List<SnapshotThing> Things()
        {
            List<SnapshotThing> things = [Named(Binds, RoleBindings.BindsPredicateName), Named(Is, PlatformPredicates.Is), Named(Site, "a site")];
            things.AddRange(Bindings().SelectMany(binding => new[] { Named(binding.Role.Id, binding.Role.Word), Named(binding.Bound, $"bound to {binding.Role.Word}") }));
            if (HoldsTheStudy) things.Add(Named(Study, "Willow Bend Site Study"));
            if (HoldsElements) things.AddRange(Elements.Select(element => Named(element.Value, $"Willow Bend {element.Key.Word}")));
            things.AddRange(Hours.Take(HoursOfADayStated).Select((id, hour) => new SnapshotThing(
                id, $"hour {hour}", false,
                new Dictionary<string, SnapshotProperty> { [EnergyBalanceNames.HourOfDay] = Number(hour), [EnergyBalanceNames.DemandShareOfDay] = Number(1.0 / 24) },
                null, [], null)));
            return things;
        }

        private List<SnapshotRelationship> Relationships()
        {
            List<SnapshotRelationship> edges = [.. Bindings().Select(binding => Edge(binding.Role.Id, Binds, binding.Bound))];
            if (StudiesASite) edges.Add(Edge(Study, Studies, Site));
            foreach (var (role, element) in Elements)
            {
                edges.Add(Edge(Study, Has, element));
                edges.Add(Edge(element, Is, Kinds[role]));
            }
            edges.AddRange(Hours.Select(hour => Edge(hour, Is, DayHourKind)));
            return edges;
        }

        private static readonly IReadOnlyList<Guid> Hours = [.. Enumerable.Range(0, 24).Select(_ => Guid.NewGuid())];

        private IEnumerable<(Role Role, Guid Bound)> Bindings() =>
            new[] { (LandIntakeRoles.StudiedSite, Studies), (PlatformRoles.Holding, Has), (EnergyBalanceRoles.DayHour, DayHourKind) }
                .Concat(Kinds.Select(kind => (kind.Key, kind.Value)))
                .Where(binding => binding.Item1 != RoleTheModelLacks);

        private static SnapshotProperty Number(double value) => new(JsonSerializer.SerializeToElement(value), "vos.Double", null);

        private static SnapshotThing Named(Guid id, string name) => new(id, name, false, [], null, [], null);

        private static SnapshotRelationship Edge(Guid subject, Guid predicate, Guid target) => new(Guid.NewGuid(), null, subject, predicate, target, [], null, []);

        private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"),
        };
    }

    // A battery that passes on 0.4 of the energy and gives back 0.8 of it loses 0.4 * (1 / 0.8 - 1) = 0.1, so 963,600 kWh are made: 110 kW of turbines.
    // The village uses 100 kW in every hour, and the 10 kW left over fill the 1,200 kWh the battery lacks in under six days.
    [Fact]
    public async Task The_balance_and_the_models_time_are_written_on_the_study_in_one_commit()
    {
        var broker = new Broker();

        var response = await RunAsync(broker);

        response.Result.Should().Be(NodeResponse.Succeeded);
        var written = Written(broker, Study);
        written[EnergyBalanceNames.Stamp].GetDateTime().Should().Be(ModelNow.UtcDateTime);
        written[EnergyBalanceNames.Generated].GetDouble().Should().BeApproximately(963_600, 1e-3);
        written[EnergyBalanceNames.WindGenerated].GetDouble().Should().BeApproximately(963_600, 1e-3);
        written[EnergyBalanceNames.SolarGenerated].GetDouble().Should().Be(0);
        written[EnergyBalanceNames.MetDirectly].GetDouble().Should().BeApproximately(876_000, 1e-3);
        written[EnergyBalanceNames.Shortfall].GetDouble().Should().Be(0);
        written[EnergyBalanceNames.SurplusPeak].GetDouble().Should().BeApproximately(10, 1e-6);
        written[EnergyBalanceNames.StorageLossShare].GetDouble().Should().BeApproximately(0.1, 1e-9);
        written[EnergyBalanceNames.OverbuildRatio].GetDouble().Should().Be(1);
        written[EnergyBalanceNames.UnservedTargetReached].GetBoolean().Should().BeTrue();
        written[EnergyBalanceNames.YearsRead].GetInt64().Should().Be(1);
    }

    [Fact]
    public async Task The_sizes_stand_on_the_studys_own_elements()
    {
        var broker = new Broker();

        await RunAsync(broker);

        var turbines = Written(broker, Broker.Elements[EnergyBalanceRoles.WindTurbines]);
        turbines[EnergyBalanceNames.InstalledPower].GetDouble().Should().BeApproximately(110, 1e-6);
        turbines[EnergyBalanceNames.Turbines].GetDouble().Should().BeApproximately(0.55, 1e-9);
        turbines[EnergyBalanceNames.FoundationsAndRoads].GetDouble().Should().BeApproximately(0.0275, 1e-9);
        turbines[EnergyBalanceNames.CapacityFactor].GetDouble().Should().BeApproximately(1, 1e-9);
        turbines[EnergyBalanceNames.CappedBySpacing].GetBoolean().Should().BeFalse();

        var storage = Written(broker, Broker.Elements[EnergyBalanceRoles.EnergyStorage]);
        storage[EnergyBalanceNames.UsableStorage].GetDouble().Should().BeApproximately(2400, 1e-6);
        storage[EnergyBalanceNames.NominalStorage].GetDouble().Should().BeApproximately(3000, 1e-6);
        storage[EnergyBalanceNames.StoragePower].GetDouble().Should().BeApproximately(160, 1e-6);
        storage[EnergyBalanceNames.StorageFloor].GetDouble().Should().BeApproximately(90, 1e-6);
        storage[EnergyBalanceNames.Containers].GetDouble().Should().BeApproximately(0.75, 1e-9);

        Written(broker, Broker.Elements[EnergyBalanceRoles.RooftopSolar])[EnergyBalanceNames.Panels].GetDouble().Should().Be(0);
        Written(broker, Broker.Elements[EnergyBalanceRoles.Agrivoltaics])[EnergyBalanceNames.PanelGround].GetDouble().Should().Be(0);
    }

    // Every hour uses the same, so a home's peak is its mean: 10,000 m2 * 87.6 kWh / 8,760 h / 100 homes = 1 kW.
    [Fact]
    public async Task The_network_is_sized_for_the_homes_even_where_the_climate_is_not_known()
    {
        var broker = new Broker { SeriesTheSiteLacks = EnergyBalanceNames.DirectRadiation };

        await RunAsync(broker);

        var written = Written(broker, Study);
        written[EnergyBalanceNames.Transformers].GetInt64().Should().Be(1);
        written[EnergyBalanceNames.HomesPerTransformer].GetDouble().Should().Be(100);
        written[EnergyBalanceNames.SubstationsArea].GetDouble().Should().Be(20);
        written[EnergyBalanceNames.Generated].ValueKind.Should().Be(JsonValueKind.Null);
        Written(broker, Broker.Elements[EnergyBalanceRoles.WindTurbines])[EnergyBalanceNames.Turbines].ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData(EnergyBalanceNames.Demand)]
    [InlineData(EnergyBalanceNames.TurbineRatedPower)]
    [InlineData(EnergyBalanceNames.YearsRequested)]
    [InlineData(EnergyBalanceNames.CropsCover)]
    public async Task A_missing_input_takes_the_balance_away_and_still_stamps_the_study(string missing)
    {
        var broker = new Broker { Inputs = { [missing] = null } };

        await RunAsync(broker);

        var written = Written(broker, Study);
        written[EnergyBalanceNames.Generated].ValueKind.Should().Be(JsonValueKind.Null);
        written[EnergyBalanceNames.UnservedTargetReached].ValueKind.Should().Be(JsonValueKind.Null);
        written[EnergyBalanceNames.Stamp].ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task A_missing_part_of_the_network_leaves_the_balance()
    {
        var broker = new Broker { Inputs = { [EnergyBalanceNames.StreetLength] = null } };

        await RunAsync(broker);

        Written(broker, Study)[EnergyBalanceNames.Transformers].ValueKind.Should().Be(JsonValueKind.Null);
        Written(broker, Study)[EnergyBalanceNames.Generated].ValueKind.Should().Be(JsonValueKind.Number);
    }

    // 87.6 MWh a year from a drawn generator are 10 kW in every hour, a tenth of what the village uses.
    [Fact]
    public async Task What_a_building_model_holds_is_counted_as_it_stands_on_a_study_that_holds_no_elements()
    {
        var broker = new Broker { HoldsElements = false, Inputs = { [EnergyBalanceNames.OtherGeneration] = 87.6 } };

        await RunAsync(broker);

        broker.Fragments.Single().GetProperty("Things").GetArrayLength().Should().Be(1);
        var written = Written(broker, Study);
        written[EnergyBalanceNames.Generated].GetDouble().Should().BeApproximately(87_600, 1e-3);
        written[EnergyBalanceNames.WindGenerated].GetDouble().Should().Be(0);
        written[EnergyBalanceNames.OverbuildRatio].ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Only_the_years_asked_for_are_read_where_the_history_is_recent()
    {
        var broker = new Broker();

        await RunAsync(broker);

        broker.Asked.Where(path => path.Contains("/observations")).Should().HaveCount(4)
            .And.OnlyContain(path => path.EndsWith("?from=2025-12-31T00:00:00Z"));
    }

    [Fact]
    public async Task An_older_history_is_read_whole()
    {
        var broker = new Broker { LastYearOfHistory = 2019 };

        await RunAsync(broker);

        Written(broker, Study)[EnergyBalanceNames.YearsRead].GetInt64().Should().Be(1);
    }

    [Fact]
    public async Task The_clock_is_read_before_the_study()
    {
        var broker = new Broker();

        await RunAsync(broker);

        broker.Asked.Should().ContainInOrder("/api/time", "/api/snapshots", $"/api/things/{Study}/properties");
    }

    [Fact]
    public async Task A_study_of_no_site_gets_a_stamp_and_no_balance()
    {
        var broker = new Broker { StudiesASite = false };

        await RunAsync(broker);

        Written(broker, Study)[EnergyBalanceNames.Generated].ValueKind.Should().Be(JsonValueKind.Null);
        Written(broker, Study)[EnergyBalanceNames.Stamp].ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task A_clock_or_a_model_out_of_reach_may_be_tried_again()
    {
        (await RunAsync(new Broker { AnswersTheModelClock = false })).Retry.Should().NotBeNull();
        (await RunAsync(new Broker { FragmentStatus = HttpStatusCode.ServiceUnavailable })).Retry.Should().NotBeNull();
    }

    [Fact]
    public async Task What_the_model_lacks_is_named_and_the_run_is_not_tried_again()
    {
        (await FailureOf(new Broker { HoldsTheStudy = false })).Should().Contain(Study.ToString());
        (await FailureOf(new Broker { RoleTheModelLacks = EnergyBalanceRoles.WindTurbines })).Should().Contain("windTurbines");
        (await FailureOf(new Broker { HoursOfADayStated = 23 })).Should().Contain("24 hours");
    }

    private static async Task<string?> FailureOf(Broker broker)
    {
        var response = await RunAsync(broker);
        response.Result.Should().Be(NodeResponse.Failed);
        response.Retry.Should().BeNull();
        broker.Fragments.Should().BeEmpty();
        return response.Error;
    }

    private static Task<NodeResponse> RunAsync(Broker broker)
    {
        var node = new EnergyBalanceNode(
            new PerCallHttpClientFactory(new MockHttpMessageHandler(broker.Answer)), NullLogger<EnergyBalanceNode>.Instance,
            "http://localhost:7243", new LaunchToken("svc-jwt"));
        var envelope = JsonSerializer.SerializeToElement(new { runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), inputs = new { subject = Study } });
        return node.HandleNodeAsync(envelope, PassedOnRequestDeadline.None(CancellationToken.None));
    }

    private static Dictionary<string, JsonElement> Written(Broker broker, Guid thing) =>
        broker.Fragments.Should().ContainSingle().Subject.GetProperty("Things").EnumerateArray()
            .Single(written => written.GetProperty("Id").GetGuid() == thing).GetProperty("Properties").EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.GetProperty("value"));
}
