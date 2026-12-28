using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Stomata.Services;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Stomata.Tests;

public class StomataNodeTests
{
    private const string MyceliumUrl = "http://localhost:7243";
    private static readonly Guid Run = Guid.Parse("81960000-0000-0000-0000-0000000000aa");
    private static readonly Guid Node = Guid.Parse("81960000-0000-0000-0000-0000000000bb");
    private static readonly DateTime FirstHour = new(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTimeOffset ModelNow = new(2027, 9, 20, 8, 0, 0, TimeSpan.Zero);

    private static readonly string[] SectorNames =
    [
        "North", "NorthNortheast", "Northeast", "EastNortheast", "East", "EastSoutheast", "Southeast", "SouthSoutheast",
        "South", "SouthSouthwest", "Southwest", "WestSouthwest", "West", "WestNorthwest", "Northwest", "NorthNorthwest",
    ];

    private static readonly (string Name, double? AtLeast, double? Below)[] Bands =
    [
        ("Under2MetresPerSecond", null, 2.0), ("From2To3MetresPerSecond", 2.0, 3.0), ("From3To5MetresPerSecond", 3.0, 5.0),
        ("From5To9MetresPerSecond", 5.0, 9.0), ("Over9MetresPerSecond", 9.0, null),
    ];

    // The study, its site, the wind rose vocabulary and the design-strategy groups as the shared template declares them.
    private sealed class Model
    {
        public static readonly Guid Study = Guid.NewGuid();
        public static readonly Guid Site = Guid.NewGuid();
        private static readonly Guid Binds = Guid.NewGuid();
        public static readonly Guid Is = Guid.NewGuid();
        private static readonly Guid Studies = Guid.NewGuid();
        private static readonly Guid InSector = Guid.NewGuid();
        private static readonly Guid InSpeedClass = Guid.NewGuid();

        private readonly List<SnapshotThing> _things = [];
        private readonly List<SnapshotRelationship> _edges = [];
        private readonly Dictionary<Guid, string> _kindNames = [];

        public static readonly Guid Has = Guid.NewGuid();
        public static readonly Guid ForMonth = Guid.NewGuid();
        public static readonly Guid PrevailsFrom = Guid.NewGuid();
        public static readonly Guid MonthlyWindKind = Guid.NewGuid();
        public static readonly Guid MonthlySunKind = Guid.NewGuid();

        public Dictionary<string, Guid> Cells { get; } = [];
        public Dictionary<string, Guid> Groups { get; } = [];
        public Dictionary<string, Guid> Sectors { get; } = [];
        public Dictionary<int, Guid> Months { get; } = [];

        public Model(
            bool studiesASite = true, string? withoutGroup = null, string? groupWithoutOrder = null, string namedAs = "",
            (Guid Id, string Name)? sharingTheHeatingOrder = null, bool holdsMonthlyWind = false, string holdingPredicateName = "has",
            bool holdsTwoThingsNamedIs = false, bool monthsStateNoOrder = false, bool holdsMonthlySun = false)
        {
            if (holdsMonthlySun)
            {
                _kindNames[MonthlySunKind] = "MonthlySun";
                Thing(MonthlySunKind, "MonthlySun", isArchetype: true);
                Bind(StomataRoles.MonthlySun, MonthlySunKind);
            }
            if (holdsMonthlyWind)
            {
                Thing(Has, holdingPredicateName);
                Bind(PlatformRoles.Holding, Has);
                Thing(ForMonth, "forMonth");
                Thing(PrevailsFrom, "prevailsFrom");
                Bind(StomataRoles.ForMonth, ForMonth);
                Bind(StomataRoles.PrevailsFrom, PrevailsFrom);
                Thing(MonthlyWindKind, "MonthlyPrevailingWind", isArchetype: true);
                Bind(StomataRoles.MonthlyPrevailingWind, MonthlyWindKind);
                var monthKind = Kind(StomataRoles.MonthOfTheYear, "MonthOfTheYear");
                foreach (var month in Enumerable.Range(1, 12))
                {
                    Months[month] = Guid.NewGuid();
                    Stated(Months[month], new DateTime(2024, month, 1).ToString("MMMM", System.Globalization.CultureInfo.InvariantCulture), monthKind,
                        monthsStateNoOrder ? [] : new() { ["order"] = new SnapshotProperty(JsonSerializer.SerializeToElement((long)month), "vos.LongInteger", null) });
                    Relate(Months[month], Is, monthKind);
                }
            }

            Thing(Binds, RoleBindings.BindsPredicateName);
            Thing(Is, "is");
            if (holdsTwoThingsNamedIs) Thing(Guid.NewGuid(), "is");
            Thing(Studies, "studies");
            Thing(InSector, "inSector");
            Thing(InSpeedClass, "inSpeedClass");
            Bind(LandIntakeRoles.StudiedSite, Studies);
            Thing(Study, "Willow Bend Site Study");
            Thing(Site, "Willow Bend");
            if (studiesASite) Relate(Study, Studies, Site);

            var sectorKind = Kind(StomataRoles.WindDirectionSector, "WindDirectionSector");
            var bandKind = Kind(StomataRoles.WindSpeedClass, "WindSpeedClass");
            var cellKind = Kind(StomataRoles.WindRoseCell, "WindRoseCell");
            var sectors = SectorNames.Select((name, at) => Sectors[name] = Member(sectorKind, name, ("centreDegrees", at * 22.5))).ToList();
            var bands = Bands.Select(band => Member(bandKind, band.Name,
                [.. new[] { ("atLeastMetresPerSecond", band.AtLeast), ("belowMetresPerSecond", band.Below) }
                    .Where(bound => bound.Item2 is not null).Select(bound => (bound.Item1, bound.Item2!.Value))])).ToList();
            foreach (var (sector, name) in sectors.Zip(SectorNames))
                foreach (var (band, bandName) in bands.Zip(Bands.Select(band => band.Name)))
                {
                    var cell = Member(cellKind, $"{name} {bandName}");
                    Relate(cell, InSector, sector);
                    Relate(cell, InSpeedClass, band);
                    Cells[$"{name} {bandName}"] = cell;
                }

            var groupKind = Kind(StomataRoles.DesignStrategyGroup, "DesignStrategyGroup");
            foreach (var (name, order, tests) in TemplateGroups.Held.Where(group => group.Name != withoutGroup))
                Groups[name] = GroupMember(groupKind, Guid.NewGuid(), namedAs + name, name == groupWithoutOrder ? null : order, tests);
            if (sharingTheHeatingOrder is { } sharing)
                Groups[sharing.Name] = GroupMember(groupKind, sharing.Id, sharing.Name, 4, TemplateGroups.Tests((HourTests.ColderThanWinterZone, true)));
        }

        private Guid GroupMember(Guid kind, Guid member, string name, long? order, IReadOnlyDictionary<string, bool> tests)
        {
            var properties = tests.ToDictionary(
                test => test.Key, test => new SnapshotProperty(JsonSerializer.SerializeToElement(test.Value), "vos.Boolean", null));
            if (order is { } placed)
                properties[DesignStrategyGroups.OrderProperty] = new SnapshotProperty(JsonSerializer.SerializeToElement(placed), "vos.LongInteger", null);
            Stated(member, name, kind, properties);
            Relate(member, Is, kind);
            return member;
        }

        public void HoldsWhatAnEarlierRunWrote(params (int Month, string Sector)[] prevailing)
        {
            foreach (var (month, monthThing) in Months)
            {
                var row = MonthlyPrevailingWinds.RowOf(Study, monthThing);
                Thing(row, $"month {month}");
                Relate(Study, Has, row);
                Relate(row, Is, MonthlyWindKind);
                Relate(row, ForMonth, monthThing);
            }
            foreach (var (month, sector) in prevailing)
                Relate(MonthlyPrevailingWinds.RowOf(Study, Months[month]), PrevailsFrom, Sectors[sector]);
        }

        // A promotion gives every Thing it copies a new identifier, so none is the one a run derives from the study or the site.
        public Dictionary<int, Guid> HoldsCopiedMonths(Guid owner, Guid kind)
        {
            var copies = Months.Keys.ToDictionary(month => month, _ => Guid.NewGuid());
            foreach (var (month, copy) in copies)
            {
                Thing(copy, $"copied month {month}");
                Relate(owner, Has, copy);
                Relate(copy, Is, kind);
                Relate(copy, ForMonth, Months[month]);
            }
            return copies;
        }

        public void HoldsTheSunAnEarlierRunWrote(IEnumerable<JsonElement> thingsWritten)
        {
            foreach (var written in thingsWritten)
                Stated(written.GetProperty("Id").GetGuid(), written.GetProperty("Name").GetString()!, MonthlySunKind,
                    written.GetProperty("Properties").EnumerateObject().ToDictionary(
                        property => property.Name, property => new SnapshotProperty(property.Value.GetProperty("value").Clone(), "vos.Double", null)));
        }

        public void HoldsTheRelationshipsAnEarlierRunWrote(IEnumerable<(Guid Subject, Guid Predicate, Guid Target)> written)
        {
            foreach (var (subject, predicate, target) in written) Relate(subject, predicate, target);
        }

        public string Answer() => JsonSerializer.Serialize(
            new SnapshotReadResult(1, new SnapshotDocument(1, _things, _edges)), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        private Guid Kind(Role role, string name)
        {
            var kind = Guid.NewGuid();
            _kindNames[kind] = name;
            Thing(kind, name, isArchetype: true);
            Bind(role, kind);
            return kind;
        }

        private Guid Member(Guid kind, string name, params (string Name, double Value)[] properties)
        {
            var member = Guid.NewGuid();
            Stated(member, name, kind, properties.ToDictionary(
                property => property.Name, property => new SnapshotProperty(JsonSerializer.SerializeToElement(property.Value), "vos.Double", null)));
            Relate(member, Is, kind);
            return member;
        }

        // The broker sends a value a member states over its kind's declaration among the overrides under that kind, not among its own properties.
        private void Stated(Guid member, string name, Guid kind, Dictionary<string, SnapshotProperty> values) =>
            _things.Add(new SnapshotThing(member, name, false, [],
                new Dictionary<string, InheritedPropertySet> { [kind.ToString()] = new(_kindNames[kind], values, null) }, [], null));

        private void Bind(Role role, Guid bound)
        {
            Thing(role.Id, role.Word);
            Relate(role.Id, Binds, bound);
        }

        private void Thing(Guid id, string name, bool isArchetype = false) =>
            _things.Add(new SnapshotThing(id, name, isArchetype, [], null, [], null));

        private void Relate(Guid subject, Guid predicate, Guid target) =>
            _edges.Add(new SnapshotRelationship(Guid.NewGuid(), null, subject, predicate, target, [], null, []));
    }

    private sealed class Broker(Model model)
    {
        public Dictionary<string, List<(DateTime At, double Value)>> Series { get; } = new()
        {
            [StomataNode.TemperatureSeries] = [(FirstHour, 30.0)],
            [StomataNode.RelativeHumiditySeries] = [(FirstHour, 50.0)],
            [StomataNode.WindSpeedSeries] = [(FirstHour, 3.4)],
            [StomataNode.WindDirectionSeries] = [(FirstHour, 100.0)],
            [StomataNode.ParticulateMatterTenSeries] = [(FirstHour, 20.0)],
            [StomataNode.ParticulateMatterTwoAndAHalfSeries] = [(FirstHour, 8.0)],
        };

        public Dictionary<string, double> ComfortInputs { get; } = new()
        {
            [StomataNode.MetabolicRate] = StatedComfort.Assumptions.MetabolicRateMet,
            [StomataNode.SummerClothing] = StatedComfort.Assumptions.SummerClothingClo,
            [StomataNode.WinterClothing] = StatedComfort.Assumptions.WinterClothingClo,
            [StomataNode.StillAirSpeed] = StatedComfort.Assumptions.StillAirMetresPerSecond,
            [StomataNode.AirMovementSpeed] = StatedComfort.Assumptions.AirMovementMetresPerSecond,
            [StomataNode.ComfortHumidityRatioLimit] = StatedComfort.Assumptions.HumidityRatioLimitGramsPerKilogram,
            [StomataNode.IndirectEvaporativeStageShare] = StatedComfort.Assumptions.IndirectEvaporativeStageShare,
        };

        public double? ComfortBandRelativeHumidityPercent { get; set; } = 50.0;
        public double? ElevationMetres { get; set; } = 0.0;
        public double? UtcOffsetSeconds { get; set; } = 0.0;
        public (double Latitude, double Longitude)? Position { get; set; }
        public double? LeastSteadiness { get; set; } = 0.1;
        public double HourlyLimitTen { get; set; } = 45.0;
        public double DailyLimitTen { get; set; } = 45.0;
        public HttpStatusCode DepositStatus { get; set; } = HttpStatusCode.Accepted;
        public bool AnswersTheModelClock { get; set; } = true;
        public TimeSpan ClockMovesOnOnceTheStudyIsRead { get; set; }
        public Dictionary<string, Func<HttpResponseMessage>> Instead { get; } = [];

        public List<string> Asked { get; } = [];
        public List<JsonElement> Deposited { get; } = [];
        public List<JsonElement> Fragments { get; } = [];
        public List<string> SnapshotsAsked { get; } = [];

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            Asked.Add($"{request.Method} {path}");
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
            if (Instead.TryGetValue(path, out var instead)) return instead();
            if (path == "/api/snapshots")
            {
                SnapshotsAsked.Add(body ?? "");
                return Json(model.Answer());
            }
            if (path == "/api/time")
                return AnswersTheModelClock
                    ? Json(JsonSerializer.Serialize(new { now = SnapshotsAsked.Count > 0 ? ModelNow + ClockMovesOnOnceTheStudyIsRead : ModelNow, rate = 1.0 }))
                    : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (path == $"/api/things/{Model.Study}/properties")
            {
                var inputs = new Dictionary<string, object>
                {
                    [$"SiteStudy.{StomataNode.HourlyAirLimitParticulateMatterTen}"] = new { Value = HourlyLimitTen },
                    [$"SiteStudy.{StomataNode.HourlyAirLimitParticulateMatterTwoAndAHalf}"] = new { Value = 15.0 },
                    [$"SiteStudy.{StomataNode.DailyAirLimitParticulateMatterTen}"] = new { Value = DailyLimitTen },
                    [$"SiteStudy.{StomataNode.DailyAirLimitParticulateMatterTwoAndAHalf}"] = new { Value = 15.0 },
                    [$"SiteStudy.{StomataNode.LeastHourlyReadingsForADailyMean}"] = new { Value = 18.0 },
                };
                foreach (var (name, value) in ComfortInputs) inputs[$"SiteStudy.{name}"] = new { Value = value };
                if (ComfortBandRelativeHumidityPercent is { } declared) inputs[$"SiteStudy.{StomataNode.ComfortBandRelativeHumidity}"] = new { Value = declared };
                if (LeastSteadiness is { } leastSteadiness) inputs[$"SiteStudy.{StomataNode.PrevailingWindLeastSteadiness}"] = new { Value = leastSteadiness };
                return Json(JsonSerializer.Serialize(inputs));
            }
            if (path == $"/api/things/{Model.Site}/properties")
            {
                var siteInputs = new Dictionary<string, object>();
                if (ElevationMetres is { } metres) siteInputs[StomataNode.ElevationProperty] = new { Value = metres };
                if (UtcOffsetSeconds is { } offset) siteInputs[StomataNode.UtcOffsetProperty] = new { Value = offset };
                if (Position is { } position)
                {
                    siteInputs["latitude"] = new { Value = position.Latitude };
                    siteInputs["longitude"] = new { Value = position.Longitude };
                }
                return Json(JsonSerializer.Serialize(siteInputs));
            }
            var observations = $"/api/things/{Model.Site}/properties/";
            if (path.StartsWith(observations) && path.EndsWith("/observations"))
            {
                var series = path[observations.Length..^"/observations".Length];
                return Series.TryGetValue(series, out var readings)
                    ? Json(JsonSerializer.Serialize(new { samples = readings.Select(reading => new { value = reading.Value, observedAt = reading.At }) }))
                    : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"error\":\"Property not found\"}") };
            }
            if (path == "/api/sediment")
            {
                if (DepositStatus != HttpStatusCode.Accepted)
                    return new HttpResponseMessage(DepositStatus) { Content = new StringContent("{\"error\":\"refused\"}") };
                Deposited.AddRange(JsonDocument.Parse(body!).RootElement.EnumerateArray().Select(item => item.Clone()));
                return new HttpResponseMessage(HttpStatusCode.Accepted);
            }
            if (path == $"/api/things/{Model.Site}/history/changed" || request.Method == HttpMethod.Delete) return Json("{}");
            if (path == "/api/model/fragment")
            {
                Fragments.Add(JsonDocument.Parse(body!).RootElement.Clone());
                return Json("{}");
            }
            throw new InvalidOperationException($"unexpected request to {path}");
        }

        public IEnumerable<JsonElement> DepositedAs(string property) =>
            Deposited.Where(item => item.GetProperty("property").GetString() == property);

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private sealed class RecordingLogger : ILogger<StomataNode>
    {
        public List<(LogLevel Level, string Message)> Logged { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Logged.Add((logLevel, formatter(state, exception)));
    }

    private static async Task<NodeResponse> WorkOutAsync(
        Broker broker, string? subject = null, ILogger<StomataNode>? logger = null, IThermalComfort? comfort = null)
    {
        var node = new StomataNode(
            new PerCallHttpClientFactory(new MockHttpMessageHandler(broker.Answer)), logger ?? NullLogger<StomataNode>.Instance, MyceliumUrl,
            comfort ?? new StatedComfort(), new LaunchToken("svc-jwt"));
        var response = await node.HandleNodeAsync(JsonDocument.Parse(
                $$$"""{"runId":"{{{Run}}}","nodeId":"{{{Node}}}","params":{},"inputs":{"subject":{{{subject ?? $"\"{Model.Study}\""}}}}}""").RootElement,
            PassedOnRequestDeadline.None(CancellationToken.None));
        await Settle.ForAsync(node.WorkFor(Model.Study), "the study's climate work ends");
        return response;
    }

    private static IEnumerable<JsonElement> ThingsWritten(Broker broker) =>
        broker.Fragments.SelectMany(fragment => fragment.GetProperty("Things").EnumerateArray());

    private static DateTime? Stamp(Broker broker) =>
        ThingsWritten(broker)
            .Where(thing => thing.GetProperty("Id").GetGuid() == Model.Study)
            .Select(thing => thing.GetProperty("Properties").GetProperty(StomataNode.StampProperty).GetProperty("value").GetDateTime())
            .Cast<DateTime?>()
            .SingleOrDefault();

    private static JsonElement StampedProperties(Broker broker) =>
        ThingsWritten(broker)
            .Single(thing => thing.GetProperty("Id").GetGuid() == Model.Study)
            .GetProperty("Properties");

    private static string? Outline(Broker broker, string outline) =>
        StampedProperties(broker).TryGetProperty(outline, out var held) ? held.GetProperty("value").GetString() : null;

    private static void AnHourOf(Broker broker, double airCelsius, double relativeHumidityPercent)
    {
        broker.Series[StomataNode.TemperatureSeries] = [(FirstHour, airCelsius)];
        broker.Series[StomataNode.RelativeHumiditySeries] = [(FirstHour, relativeHumidityPercent)];
    }

    [Fact]
    public async Task An_hour_of_climate_writes_its_wind_rose_cell_humidity_ratio_and_windows_open_on_the_site()
    {
        var model = new Model();
        var broker = new Broker(model);

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        broker.Deposited.Should().OnlyContain(item => item.GetProperty("objectId").GetGuid() == Model.Site
                                                      && item.GetProperty("observedAt").GetDateTime() == FirstHour);
        broker.DepositedAs(StomataNode.WindRoseCellReading).Single().GetProperty("value").GetGuid()
            .Should().Be(model.Cells["East From3To5MetresPerSecond"]);
        broker.DepositedAs(StomataNode.HumidityRatioReading).Single().GetProperty("value").GetDouble().Should().BeApproximately(13.31, 0.01);
        broker.DepositedAs(StomataNode.WindowsOpenOnHourlyAirReading).Single().GetProperty("value").GetDouble().Should().Be(1.0);
        broker.DepositedAs(StomataNode.WindowsOpenOnDailyAirReading).Should().BeEmpty("one hour is not a day of readings");
    }

    [Fact]
    public async Task A_day_of_climate_writes_windows_open_on_daily_air_from_the_eighteenth_hour_on()
    {
        var broker = new Broker(new Model());
        var day = Enumerable.Range(0, 24).Select(hour => FirstHour.AddHours(hour)).ToList();
        broker.Series[StomataNode.ParticulateMatterTenSeries] = [.. day.Select(at => (at, 40.0))];
        broker.Series[StomataNode.ParticulateMatterTwoAndAHalfSeries] = [.. day.Select(at => (at, 10.0))];

        await WorkOutAsync(broker);

        broker.DepositedAs(StomataNode.WindowsOpenOnDailyAirReading).Select(item => item.GetProperty("observedAt").GetDateTime())
            .Should().Equal(day.Skip(17));
        broker.DepositedAs(StomataNode.WindowsOpenOnHourlyAirReading).Should().HaveCount(24);
    }

    [Fact]
    public async Task Each_figure_reads_its_own_pair_of_limits_from_the_study()
    {
        var broker = new Broker(new Model()) { HourlyLimitTen = 15.0 };
        var day = Enumerable.Range(0, 24).Select(hour => FirstHour.AddHours(hour)).ToList();
        broker.Series[StomataNode.ParticulateMatterTenSeries] = [.. day.Select(at => (at, 20.0))];
        broker.Series[StomataNode.ParticulateMatterTwoAndAHalfSeries] = [.. day.Select(at => (at, 8.0))];

        await WorkOutAsync(broker);

        broker.DepositedAs(StomataNode.WindowsOpenOnHourlyAirReading).Should().OnlyContain(item => item.GetProperty("value").GetDouble() == 0.0);
        broker.DepositedAs(StomataNode.WindowsOpenOnDailyAirReading).Should().OnlyContain(item => item.GetProperty("value").GetDouble() == 1.0);
    }

    [Fact]
    public async Task The_stamp_is_written_last_after_every_reading_is_committed_and_the_history_change_is_reported()
    {
        var broker = new Broker(new Model());

        await WorkOutAsync(broker);

        var writes = broker.Asked.Where(asked => asked.StartsWith("POST") && !asked.EndsWith("/api/snapshots")).ToList();
        writes.Should().Equal("POST /api/sediment", $"POST /api/things/{Model.Site}/history/changed", "POST /api/model/fragment");
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    // The rose's shares are taken over the hours that have a cell, so a calm hour is left out of every share.
    [Fact]
    public async Task A_calm_hour_writes_no_wind_rose_cell_and_still_writes_the_rest()
    {
        var broker = new Broker(new Model());
        broker.Series[StomataNode.WindSpeedSeries] = [(FirstHour, 0.0)];

        await WorkOutAsync(broker);

        broker.DepositedAs(StomataNode.WindRoseCellReading).Should().BeEmpty();
        broker.DepositedAs(StomataNode.HumidityRatioReading).Should().ContainSingle();
        broker.DepositedAs(StomataNode.WindowsOpenOnHourlyAirReading).Should().ContainSingle();
    }

    private static readonly string[] EveryHourlyReading =
    [
        StomataNode.WindRoseCellReading, StomataNode.HumidityRatioReading, StomataNode.WindowsOpenOnHourlyAirReading,
        StomataNode.DesignStrategyGroupReading, StomataNode.ComfortableInSummerClothingReading, StomataNode.ComfortableInWinterClothingReading,
    ];

    [Theory]
    [InlineData(StomataNode.TemperatureSeries, new[]
    {
        StomataNode.HumidityRatioReading, StomataNode.DesignStrategyGroupReading, StomataNode.ComfortableInSummerClothingReading,
        StomataNode.ComfortableInWinterClothingReading,
    })]
    [InlineData(StomataNode.RelativeHumiditySeries, new[]
    {
        StomataNode.HumidityRatioReading, StomataNode.DesignStrategyGroupReading, StomataNode.ComfortableInSummerClothingReading,
        StomataNode.ComfortableInWinterClothingReading,
    })]
    [InlineData(StomataNode.WindSpeedSeries, new[] { StomataNode.WindRoseCellReading })]
    [InlineData(StomataNode.WindDirectionSeries, new[] { StomataNode.WindRoseCellReading })]
    [InlineData(StomataNode.ParticulateMatterTenSeries, new[] { StomataNode.WindowsOpenOnHourlyAirReading })]
    [InlineData(StomataNode.ParticulateMatterTwoAndAHalfSeries, new[] { StomataNode.WindowsOpenOnHourlyAirReading })]
    public async Task An_hour_missing_one_series_writes_no_reading_that_needs_it_and_every_reading_that_does_not(string missing, string[] unwritten)
    {
        var broker = new Broker(new Model());
        broker.Series.Remove(missing);

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        broker.Deposited.Select(item => item.GetProperty("property").GetString())
            .Should().BeEquivalentTo(EveryHourlyReading.Except(unwritten));
        Stamp(broker).Should().NotBeNull();
    }

    [Theory]
    [InlineData(25.0, 40.0, "ComfortableAsItIs")]
    [InlineData(29.5, 30.0, "WithAirMovement")]
    [InlineData(25.0, 90.0, "DehumidificationNeeded")]
    [InlineData(15.0, 50.0, "HeatingNeeded")]
    [InlineData(35.0, 20.0, "DirectEvaporativeCooling")]
    [InlineData(42.0, 15.7, "TwoStageEvaporativeCooling")]
    [InlineData(35.0, 60.0, "CoolingSystemNeeded")]
    public async Task An_hour_writes_a_reading_naming_the_design_strategy_group_it_goes_into(
        double airCelsius, double relativeHumidityPercent, string group)
    {
        var model = new Model();
        var broker = new Broker(model);
        AnHourOf(broker, airCelsius, relativeHumidityPercent);

        await WorkOutAsync(broker);

        broker.DepositedAs(StomataNode.DesignStrategyGroupReading).Single().GetProperty("value").GetGuid().Should().Be(model.Groups[group]);
    }

    [Fact]
    public async Task A_group_whose_order_and_tests_are_stated_over_its_kind_takes_its_hours()
    {
        var model = new Model();
        var broker = new Broker(model);
        AnHourOf(broker, 25.0, 40.0);

        await WorkOutAsync(broker);

        broker.DepositedAs(StomataNode.DesignStrategyGroupReading).Should().ContainSingle().Which.GetProperty("value").GetGuid()
            .Should().Be(model.Groups["ComfortableAsItIs"]);
    }

    [Fact]
    public async Task A_sector_and_a_speed_class_whose_bounds_are_stated_over_their_kinds_place_an_hour_in_its_wind_rose_cell()
    {
        var model = new Model();
        var broker = new Broker(model);

        await WorkOutAsync(broker);

        broker.DepositedAs(StomataNode.WindRoseCellReading).Should().ContainSingle().Which.GetProperty("value").GetGuid()
            .Should().Be(model.Cells["East From3To5MetresPerSecond"]);
    }

    [Fact]
    public async Task A_month_whose_order_is_stated_over_its_kind_is_related_to_its_prevailing_sector()
    {
        var model = new Model(holdsMonthlyWind: true);
        var broker = new Broker(model);
        Winds(broker, (InJanuary, 10.0, 90.0));

        await WorkOutAsync(broker);

        MonthlyWrite(broker).Should().NotBeNull("the study holds no month's thing yet");
        Edges(MonthlyWrite(broker)!.Value, "Relationships").Should().Contain((Row(model, 1), Model.PrevailsFrom, model.Sectors["East"]));
    }

    [Fact]
    public async Task An_hour_whose_group_the_model_does_not_hold_goes_into_the_next_group_that_takes_it()
    {
        var model = new Model(withoutGroup: DesignStrategy.HeatingNeeded);
        var broker = new Broker(model);
        AnHourOf(broker, 15.0, 50.0);

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        GroupWritten(broker).Should().Be(model.Groups[DesignStrategy.CoolingSystemNeeded]);
        broker.DepositedAs(StomataNode.HumidityRatioReading).Should().ContainSingle();
    }

    [Fact]
    public async Task A_group_renamed_in_the_model_still_takes_its_hours()
    {
        var model = new Model(namedAs: "the project's ");
        var broker = new Broker(model);
        AnHourOf(broker, 15.0, 50.0);

        await WorkOutAsync(broker);

        GroupWritten(broker).Should().Be(model.Groups[DesignStrategy.HeatingNeeded]);
    }

    [Fact]
    public async Task A_group_with_no_order_is_never_tried_and_the_run_names_it_once()
    {
        var model = new Model(groupWithoutOrder: DesignStrategy.HeatingNeeded);
        var broker = new Broker(model);
        broker.Series[StomataNode.TemperatureSeries] = [(FirstHour, 15.0), (FirstHour.AddHours(1), 14.0)];
        broker.Series[StomataNode.RelativeHumiditySeries] = [(FirstHour, 50.0), (FirstHour.AddHours(1), 50.0)];
        var logger = new RecordingLogger();

        await WorkOutAsync(broker, logger: logger);

        broker.DepositedAs(StomataNode.DesignStrategyGroupReading).Select(item => item.GetProperty("value").GetGuid())
            .Should().Equal(model.Groups[DesignStrategy.CoolingSystemNeeded], model.Groups[DesignStrategy.CoolingSystemNeeded]);
        logger.Logged.Where(logged => logged.Message.Contains(DesignStrategy.HeatingNeeded)).Should().ContainSingle()
            .Which.Level.Should().Be(LogLevel.Warning);
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000001", true)]
    [InlineData("ffffffff-ffff-ffff-ffff-ffffffffffff", false)]
    public async Task Two_groups_sharing_an_order_are_tried_by_identifier_and_the_run_names_both_once(string sharingId, bool sharingGroupFirst)
    {
        const string sharing = "sharing the heating order";
        var model = new Model(sharingTheHeatingOrder: (Guid.Parse(sharingId), sharing));
        var broker = new Broker(model);
        AnHourOf(broker, 15.0, 50.0);
        var logger = new RecordingLogger();

        await WorkOutAsync(broker, logger: logger);

        GroupWritten(broker).Should().Be(model.Groups[sharingGroupFirst ? sharing : DesignStrategy.HeatingNeeded]);
        var named = logger.Logged.Where(logged => logged.Message.Contains(sharing)).Should().ContainSingle().Subject;
        named.Level.Should().Be(LogLevel.Warning);
        named.Message.Should().Contain(DesignStrategy.HeatingNeeded);
    }

    private static Guid GroupWritten(Broker broker) =>
        broker.DepositedAs(StomataNode.DesignStrategyGroupReading).Single().GetProperty("value").GetGuid();

    [Theory]
    [MemberData(nameof(EveryComfortInput))]
    public async Task A_study_missing_a_comfort_input_writes_no_group_and_no_outline_and_still_writes_the_rest(string input)
    {
        var broker = new Broker(new Model());
        broker.ComfortInputs.Remove(input);

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        broker.DepositedAs(StomataNode.DesignStrategyGroupReading).Should().BeEmpty();
        broker.DepositedAs(StomataNode.HumidityRatioReading).Should().ContainSingle();
        StomataNode.Outlines.Select(outline => Outline(broker, outline)).Should().OnlyContain(outline => outline == null);
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    public static TheoryData<string> EveryComfortInput() => new(StomataNode.ComfortInputs.ToArray());

    private static readonly string[] ClothingOutlines = [StomataNode.ComfortInSummerClothingOutline, StomataNode.ComfortInWinterClothingOutline];

    private static readonly string[] ClothingReadings = [StomataNode.ComfortableInSummerClothingReading, StomataNode.ComfortableInWinterClothingReading];

    private static double? Limit(Broker broker, string limit) =>
        StampedProperties(broker).TryGetProperty(limit, out var held) ? held.GetProperty("value").GetDouble() : null;

    private static IEnumerable<double> Marks(Broker broker, string reading) =>
        broker.DepositedAs(reading).Select(item => item.GetProperty("value").GetDouble());

    [Fact]
    public async Task The_four_comfort_limits_and_the_two_clothing_outlines_land_with_the_stamp()
    {
        var broker = new Broker(new Model());

        await WorkOutAsync(broker);

        Limit(broker, StomataNode.SummerComfortLower).Should().BeApproximately(24.0, 0.001);
        Limit(broker, StomataNode.SummerComfortUpper).Should().BeApproximately(28.0, 0.001);
        Limit(broker, StomataNode.WinterComfortLower).Should().BeApproximately(20.0, 0.001);
        Limit(broker, StomataNode.WinterComfortUpper).Should().BeApproximately(24.0, 0.001);
        StomataNode.ComfortLimits.Select(limit => StampedProperties(broker).GetProperty(limit).GetProperty("typeInfo").GetString())
            .Should().OnlyContain(type => type == "vos.Double");
        var drawn = new ZoneOutlines(StatedComfort.Strategies(), []);
        Outline(broker, StomataNode.ComfortInSummerClothingOutline).Should().Be(drawn.ComfortInSummerClothing()).And.NotBe(ZoneOutlines.EmptyPolygon);
        Outline(broker, StomataNode.ComfortInWinterClothingOutline).Should().Be(drawn.ComfortInWinterClothing()).And.NotBe(ZoneOutlines.EmptyPolygon);
    }

    // Half a vote is two degrees in the stated model, and each ten points of humidity under 50 % adds 0.4 °C to a limit here.
    private sealed class ComfortThatFeelsHumidity : IThermalComfort
    {
        public double PredictedMeanVote(
            double airCelsius, double relativeHumidityPercent, double clothingClo, double airSpeedMetresPerSecond, double metabolicRateMet,
            double pressureKilopascals) =>
            new StatedComfort().PredictedMeanVote(airCelsius, relativeHumidityPercent, clothingClo, airSpeedMetresPerSecond, metabolicRateMet, pressureKilopascals)
            + (relativeHumidityPercent - 50) / 100;
    }

    [Fact]
    public async Task The_limits_are_read_at_the_humidity_the_study_declares()
    {
        var broker = new Broker(new Model()) { ComfortBandRelativeHumidityPercent = 30.0 };

        await WorkOutAsync(broker, comfort: new ComfortThatFeelsHumidity());

        Limit(broker, StomataNode.SummerComfortLower).Should().BeApproximately(24.8, 0.001);
        Limit(broker, StomataNode.SummerComfortUpper).Should().BeApproximately(28.8, 0.001);
    }

    [Fact]
    public async Task A_changed_assumption_writes_new_limits_and_a_new_outline_on_the_next_run()
    {
        var broker = new Broker(new Model());
        await WorkOutAsync(broker);
        var outlineBefore = Outline(broker, StomataNode.ComfortInSummerClothingOutline);
        broker.Fragments.Clear();
        broker.ComfortInputs[StomataNode.SummerClothing] = 1.0;

        await WorkOutAsync(broker);

        Limit(broker, StomataNode.SummerComfortLower).Should().BeApproximately(20.0, 0.001);
        Limit(broker, StomataNode.SummerComfortUpper).Should().BeApproximately(24.0, 0.001);
        Outline(broker, StomataNode.ComfortInSummerClothingOutline).Should().NotBeNull().And.NotBe(outlineBefore);
    }

    [Fact]
    public async Task A_study_that_declares_no_humidity_gets_no_limit_and_still_gets_the_clothing_outlines_and_readings()
    {
        var broker = new Broker(new Model()) { ComfortBandRelativeHumidityPercent = null };

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        StomataNode.ComfortLimits.Select(limit => Limit(broker, limit)).Should().OnlyContain(limit => limit == null);
        ClothingOutlines.Select(outline => Outline(broker, outline)).Should().NotContainNulls();
        ClothingReadings.Select(reading => broker.DepositedAs(reading).Count()).Should().OnlyContain(count => count == 1);
    }

    [Theory]
    [MemberData(nameof(EveryComfortInput))]
    public async Task A_study_missing_a_comfort_input_gets_no_limit_and_no_clothing_reading(string input)
    {
        var broker = new Broker(new Model());
        broker.ComfortInputs.Remove(input);

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        StomataNode.ComfortLimits.Select(limit => Limit(broker, limit)).Should().OnlyContain(limit => limit == null);
        ClothingReadings.SelectMany(broker.DepositedAs).Should().BeEmpty();
    }

    [Fact]
    public async Task A_site_without_an_elevation_gets_no_limit_and_no_clothing_reading()
    {
        var broker = new Broker(new Model()) { ElevationMetres = null };

        await WorkOutAsync(broker);

        StomataNode.ComfortLimits.Select(limit => Limit(broker, limit)).Should().OnlyContain(limit => limit == null);
        ClothingReadings.SelectMany(broker.DepositedAs).Should().BeEmpty();
    }

    [Fact]
    public async Task A_site_with_no_history_still_gets_the_limits_and_the_clothing_outlines()
    {
        var broker = new Broker(new Model());
        broker.Series.Clear();

        await WorkOutAsync(broker);

        StomataNode.ComfortLimits.Select(limit => Limit(broker, limit)).Should().NotContainNulls();
        ClothingOutlines.Select(outline => Outline(broker, outline)).Should().NotContainNulls();
    }

    [Theory]
    [InlineData(25.0, 40.0, 1.0, 0.0)]
    [InlineData(22.0, 40.0, 0.0, 1.0)]
    [InlineData(24.0, 40.0, 1.0, 1.0)]
    [InlineData(25.0, 90.0, 0.0, 0.0)]
    public async Task An_hour_is_marked_comfortable_or_not_in_each_clothing_level_by_its_own_temperature_and_humidity(
        double airCelsius, double relativeHumidityPercent, double inSummerClothing, double inWinterClothing)
    {
        var broker = new Broker(new Model());
        AnHourOf(broker, airCelsius, relativeHumidityPercent);

        await WorkOutAsync(broker);

        Marks(broker, StomataNode.ComfortableInSummerClothingReading).Should().Equal(inSummerClothing);
        Marks(broker, StomataNode.ComfortableInWinterClothingReading).Should().Equal(inWinterClothing);
        ClothingReadings.SelectMany(broker.DepositedAs).Should().OnlyContain(item =>
            item.GetProperty("objectId").GetGuid() == Model.Site && item.GetProperty("observedAt").GetDateTime() == FirstHour);
    }

    [Fact]
    public async Task The_four_outlines_land_with_the_stamp_and_are_drawn_from_the_studys_inputs_and_the_sites_hours()
    {
        var broker = new Broker(new Model());
        AnHourOf(broker, 42.0, 15.7);

        await WorkOutAsync(broker);

        var drawn = new ZoneOutlines(StatedComfort.Strategies(), [(42.0, Psychrometrics.HumidityRatioGramsPerKilogram(42.0, 15.7, 0.0))]);
        Outline(broker, StomataNode.ComfortInStillAirOutline).Should().Be(drawn.ComfortInStillAir());
        Outline(broker, StomataNode.ComfortWithAirMovementOutline).Should().Be(drawn.ComfortWithAirMovement());
        Outline(broker, StomataNode.DirectEvaporativeCoolingOutline)
            .Should().Be(drawn.DirectEvaporativeCooling()).And.NotBe(ZoneOutlines.EmptyPolygon);
        Outline(broker, StomataNode.TwoStageEvaporativeCoolingOutline)
            .Should().Be(drawn.TwoStageEvaporativeCooling()).And.NotBe(ZoneOutlines.EmptyPolygon);
        StomataNode.Outlines.Select(outline => StampedProperties(broker).GetProperty(outline).GetProperty("typeInfo").GetString())
            .Should().OnlyContain(type => type == "vos.ChartShape");
    }

    [Fact]
    public async Task Each_humidity_curve_lands_with_the_stamp_and_is_drawn_from_the_sites_elevation_and_hours()
    {
        var broker = new Broker(new Model()) { ElevationMetres = 500 };
        AnHourOf(broker, 30.5, 50.0);

        await WorkOutAsync(broker);

        var drawn = new HumidityCurves(
            Psychrometrics.PressureAtElevationKilopascals(500), [(30.5, Psychrometrics.HumidityRatioGramsPerKilogram(30.5, 50.0, 500))]);
        StomataNode.HumidityCurveOutlines.Values.Should().BeEquivalentTo(HumidityCurves.Percentages);
        StomataNode.HumidityCurveOutlines.Should().OnlyContain(curve => Outline(broker, curve.Key) == drawn.At(curve.Value));
        StomataNode.HumidityCurveOutlines.Keys.Select(curve => StampedProperties(broker).GetProperty(curve).GetProperty("typeInfo").GetString())
            .Should().OnlyContain(type => type == "vos.ChartShape");
        drawn.At(50).Should().NotBe(HumidityCurves.EmptyLine);
    }

    [Fact]
    public async Task A_study_missing_a_comfort_input_still_gets_its_humidity_curves()
    {
        var broker = new Broker(new Model());
        broker.ComfortInputs.Remove(StomataNode.MetabolicRate);

        await WorkOutAsync(broker);

        StomataNode.HumidityCurveOutlines.Keys.Select(curve => Outline(broker, curve)).Should().NotContainNulls();
    }

    [Fact]
    public async Task The_same_inputs_and_hours_write_the_same_outline_text_twice()
    {
        var first = new Broker(new Model());
        var second = new Broker(new Model());
        AnHourOf(first, 42.0, 15.7);
        AnHourOf(second, 42.0, 15.7);

        await WorkOutAsync(first);
        await WorkOutAsync(second);

        var written = StomataNode.Outlines.Select(outline => Outline(first, outline)).ToList();
        written.Should().NotContainNulls();
        StomataNode.Outlines.Select(outline => Outline(second, outline)).Should().Equal(written);
    }

    [Fact]
    public async Task A_mild_climate_writes_each_evaporative_outline_as_the_empty_polygon()
    {
        var broker = new Broker(new Model());
        AnHourOf(broker, 20.0, 50.0);

        await WorkOutAsync(broker);

        Outline(broker, StomataNode.DirectEvaporativeCoolingOutline).Should().Be(ZoneOutlines.EmptyPolygon);
        Outline(broker, StomataNode.TwoStageEvaporativeCoolingOutline).Should().Be(ZoneOutlines.EmptyPolygon);
    }

    [Fact]
    public async Task The_snapshot_read_asks_for_the_design_strategy_groups_by_their_role()
    {
        var broker = new Broker(new Model());

        await WorkOutAsync(broker);

        broker.SnapshotsAsked.Single().Should().Contain(StomataRoles.DesignStrategyGroup.Id.ToString());
    }

    [Fact]
    public async Task An_hours_snow_is_written_on_the_site_as_its_precipitation_less_its_rain()
    {
        var broker = new Broker(new Model());
        broker.Series["precipitationMillimetres"] = [(FirstHour, 2.0)];
        broker.Series["rainMillimetres"] = [(FirstHour, 0.5)];

        await WorkOutAsync(broker);

        var written = broker.DepositedAs("snowfallWaterMillimetres").Should().ContainSingle().Which;
        written.GetProperty("value").GetDouble().Should().Be(1.5);
        written.GetProperty("observedAt").GetDateTime().Should().Be(FirstHour);
    }

    [Fact]
    public async Task A_site_with_no_history_at_all_writes_no_reading_and_still_writes_the_stamp()
    {
        var broker = new Broker(new Model());
        broker.Series.Clear();

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        broker.Asked.Should().NotContain(asked => asked.EndsWith("/api/sediment") || asked.EndsWith("/history/changed"));
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
        Outline(broker, StomataNode.ComfortInStillAirOutline).Should().NotBe(ZoneOutlines.EmptyPolygon).And.NotBeNull();
        Outline(broker, StomataNode.DirectEvaporativeCoolingOutline).Should().Be(ZoneOutlines.EmptyPolygon);
        Outline(broker, StomataNode.TwoStageEvaporativeCoolingOutline).Should().Be(ZoneOutlines.EmptyPolygon);
    }

    [Fact]
    public async Task A_site_whose_climate_data_point_has_no_elevation_writes_no_humidity_ratio()
    {
        var broker = new Broker(new Model()) { ElevationMetres = null };

        await WorkOutAsync(broker);

        broker.DepositedAs(StomataNode.HumidityRatioReading).Should().BeEmpty();
        broker.DepositedAs(StomataNode.DesignStrategyGroupReading).Should().BeEmpty();
        StomataNode.Outlines.Concat(StomataNode.HumidityCurveOutlines.Keys).Select(outline => Outline(broker, outline))
            .Should().OnlyContain(outline => outline == null);
        broker.DepositedAs(StomataNode.WindRoseCellReading).Should().ContainSingle();
    }

    [Fact]
    public async Task A_study_whose_inputs_the_model_does_not_hold_writes_no_windows_open_figure_and_still_writes_the_rest()
    {
        var broker = new Broker(new Model());
        broker.Instead[PathOf("the study's inputs")] = () =>
            new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"error\":\"Thing not found\"}") };

        var response = await WorkOutAsync(broker);

        response.Result.Should().Be(NodeResponse.Succeeded, response.Error);
        broker.DepositedAs(StomataNode.WindowsOpenOnHourlyAirReading).Should().BeEmpty();
        broker.DepositedAs(StomataNode.WindowsOpenOnDailyAirReading).Should().BeEmpty();
        broker.DepositedAs(StomataNode.WindRoseCellReading).Should().ContainSingle();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task A_study_that_studies_no_site_writes_only_the_stamp()
    {
        var broker = new Broker(new Model(studiesASite: false));

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        broker.Deposited.Should().BeEmpty();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
        StampedProperties(broker).EnumerateObject().Select(property => property.Name).Should().Equal(StomataNode.StampProperty);
    }

    // The model's clock here stands in 2027, so a stamp taken off this machine's clock could not match it.
    [Fact]
    public async Task The_stamp_is_the_models_time_and_not_this_machines()
    {
        var broker = new Broker(new Model());

        await WorkOutAsync(broker);

        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
        broker.Asked.Should().Contain("GET /api/time");
    }

    [Fact]
    public async Task A_model_clock_that_cannot_be_read_fails_as_one_to_try_again_before_anything_is_read_or_deposited_and_writes_no_stamp()
    {
        var broker = new Broker(new Model()) { AnswersTheModelClock = false };

        var response = await WorkOutAsync(broker);

        response.Result.Should().Be(NodeResponse.Failed);
        response.Retry.Should().NotBeNull();
        broker.SnapshotsAsked.Should().BeEmpty();
        broker.Deposited.Should().BeEmpty();
        broker.Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task The_stamp_is_the_models_now_read_before_the_study_so_a_correction_made_during_the_run_is_later()
    {
        var broker = new Broker(new Model()) { ClockMovesOnOnceTheStudyIsRead = TimeSpan.FromMinutes(1) };

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    private static void LoggedWithTheStudyAndTheStep(RecordingLogger logger, string words) =>
        logger.Logged.Should().ContainSingle(entry => entry.Level == LogLevel.Error).Which.Message
            .Should().Contain(Model.Study.ToString()).And.Contain(Run.ToString()).And.Contain(Node.ToString()).And.Contain(words);

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "could not take the hourly readings now")]
    [InlineData(HttpStatusCode.NotFound, "refused the hourly readings")]
    public async Task A_deposit_the_model_cannot_take_or_refuses_is_logged_with_the_study_and_the_step_and_writes_no_stamp(
        HttpStatusCode answer, string words)
    {
        var broker = new Broker(new Model()) { DepositStatus = answer };
        var logger = new RecordingLogger();

        var response = await WorkOutAsync(broker, logger: logger);

        response.Result.Should().Be(NodeResponse.Succeeded);
        LoggedWithTheStudyAndTheStep(logger, words);
        broker.Fragments.Should().BeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("\"not an identifier\"")]
    public async Task A_subject_naming_no_study_fails_the_node(string subject)
    {
        var response = await WorkOutAsync(new Broker(new Model()), subject);

        response.Result.Should().Be(NodeResponse.Failed);
        response.Retry.Should().BeNull();
    }

    [Fact]
    public async Task A_study_the_model_does_not_hold_fails_the_node_and_writes_no_stamp()
    {
        var broker = new Broker(new Model());

        var response = await WorkOutAsync(broker, $"\"{Guid.NewGuid()}\"");

        response.Result.Should().Be(NodeResponse.Failed);
        response.Retry.Should().BeNull();
        response.Error.Should().Contain("holds no study");
        broker.Fragments.Should().BeEmpty();
    }

    [Theory]
    [InlineData("the snapshot", HttpStatusCode.ServiceUnavailable, true, "The model could not be read")]
    [InlineData("the snapshot", HttpStatusCode.Forbidden, false, "The model refused the read")]
    public async Task A_model_that_cannot_answer_now_fails_as_one_to_try_again_and_one_that_refuses_fails_the_node(
        string asked, HttpStatusCode answer, bool triedAgain, string words)
    {
        var broker = new Broker(new Model());
        broker.Instead[PathOf(asked)] = () => new HttpResponseMessage(answer) { Content = new StringContent("{\"error\":\"no\"}") };

        var response = await WorkOutAsync(broker);

        response.Result.Should().Be(NodeResponse.Failed);
        (response.Retry is not null).Should().Be(triedAgain);
        response.Error.Should().Contain(words);
    }

    [Theory]
    [InlineData("the study's inputs", HttpStatusCode.ServiceUnavailable, "could not answer")]
    [InlineData("the study's inputs", HttpStatusCode.Forbidden, "The model refused /api/things/")]
    [InlineData("the stamp", HttpStatusCode.InternalServerError, "could not take the stamp")]
    [InlineData("the stamp", HttpStatusCode.BadRequest, "refused the stamp")]
    public async Task A_model_that_cannot_answer_or_refuses_after_the_answer_is_logged_with_the_study_and_the_step_and_writes_no_stamp(
        string asked, HttpStatusCode answer, string words)
    {
        var broker = new Broker(new Model());
        broker.Instead[PathOf(asked)] = () => new HttpResponseMessage(answer) { Content = new StringContent("{\"error\":\"no\"}") };
        var logger = new RecordingLogger();

        var response = await WorkOutAsync(broker, logger: logger);

        response.Result.Should().Be(NodeResponse.Succeeded);
        LoggedWithTheStudyAndTheStep(logger, words);
        Stamp(broker).Should().BeNull();
    }

    [Fact]
    public async Task A_model_that_cannot_be_reached_for_the_snapshot_fails_as_one_to_try_again_and_writes_no_stamp()
    {
        var broker = new Broker(new Model());
        broker.Instead[PathOf("the snapshot")] = () => throw new HttpRequestException("connection refused");

        var response = await WorkOutAsync(broker);

        response.Result.Should().Be(NodeResponse.Failed);
        response.Retry.Should().NotBeNull();
        response.Error.Should().Contain("The model could not be read");
        broker.Fragments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_model_that_cannot_be_reached_for_the_study_inputs_is_logged_with_the_study_and_the_step_and_writes_no_stamp()
    {
        var broker = new Broker(new Model());
        broker.Instead[PathOf("the study's inputs")] = () => throw new HttpRequestException("connection refused");
        var logger = new RecordingLogger();

        var response = await WorkOutAsync(broker, logger: logger);

        response.Result.Should().Be(NodeResponse.Succeeded);
        LoggedWithTheStudyAndTheStep(logger, "could not be reached for");
        broker.Fragments.Should().BeEmpty();
    }

    private static readonly DateTime InJanuary = new(2025, 1, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime InMarch = new(2025, 3, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime InJuly = new(2025, 7, 10, 12, 0, 0, DateTimeKind.Utc);

    private static void Winds(Broker broker, params (DateTime At, double Speed, double Direction)[] hours)
    {
        broker.Series[StomataNode.WindSpeedSeries] = [.. hours.Select(hour => (hour.At, hour.Speed))];
        broker.Series[StomataNode.WindDirectionSeries] = [.. hours.Select(hour => (hour.At, hour.Direction))];
    }

    private static JsonElement? MonthlyWrite(Broker broker) =>
        broker.Fragments.Where(fragment => fragment.TryGetProperty("Relationships", out _) || fragment.TryGetProperty("Retractions", out _))
            .Cast<JsonElement?>().SingleOrDefault();

    private static IEnumerable<(Guid Subject, Guid Predicate, Guid Target)> Edges(JsonElement fragment, string list) =>
        fragment.TryGetProperty(list, out var edges)
            ? [.. edges.EnumerateArray().Select(edge =>
                (edge.GetProperty("Subject").GetGuid(), edge.GetProperty("Predicate").GetGuid(), edge.GetProperty("Target").GetGuid()))]
            : [];

    private static Guid Row(Model model, int month) => MonthlyPrevailingWinds.RowOf(Model.Study, model.Months[month]);

    [Fact]
    public async Task The_study_holds_each_months_thing_along_the_predicate_the_holding_role_binds_whatever_its_name()
    {
        var model = new Model(holdsMonthlyWind: true, holdingPredicateName: "keeps");
        var broker = new Broker(model);
        Winds(broker, (InJanuary, 10.0, 90.0));

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        MonthlyWrite(broker).Should().NotBeNull("the holding role names the predicate, so no predicate called has is needed");
        Edges(MonthlyWrite(broker)!.Value, "Relationships").Where(edge => edge.Subject == Model.Study)
            .Should().BeEquivalentTo(Enumerable.Range(1, 12).Select(month => (Model.Study, Model.Has, Row(model, month))));
    }

    [Fact]
    public async Task A_first_run_makes_each_months_thing_on_the_study_and_relates_each_steady_month_to_its_sector_before_the_stamp()
    {
        var model = new Model(holdsMonthlyWind: true);
        var broker = new Broker(model);
        Winds(broker, (InJanuary, 10.0, 90.0), (InJuly, 10.0, 90.0), (InJuly.AddHours(1), 2.0, 0.0));

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        var write = MonthlyWrite(broker)!.Value;
        var rows = Enumerable.Range(1, 12).ToDictionary(month => month, month => Row(model, month));
        write.GetProperty("Things").EnumerateArray().Select(thing => thing.GetProperty("Id").GetGuid()).Should().BeEquivalentTo(rows.Values);
        Edges(write, "Relationships").Should().BeEquivalentTo(rows
            .SelectMany(row => new[]
            {
                (Model.Study, Model.Has, row.Value), (row.Value, Model.Is, Model.MonthlyWindKind), (row.Value, Model.ForMonth, model.Months[row.Key]),
            })
            .Append((rows[1], Model.PrevailsFrom, model.Sectors["East"]))
            .Append((rows[7], Model.PrevailsFrom, model.Sectors["EastNortheast"])));
        Edges(write, "Retractions").Should().BeEmpty();
        broker.Asked.Where(asked => asked.StartsWith("POST") && !asked.EndsWith("/api/snapshots")).Should().Equal(
            "POST /api/sediment", $"POST /api/things/{Model.Site}/history/changed", "POST /api/model/fragment", "POST /api/model/fragment");
        broker.Fragments[^1].GetProperty("Things")[0].GetProperty("Id").GetGuid().Should().Be(Model.Study);
    }

    [Fact]
    public async Task A_later_run_writes_only_the_month_whose_sector_moved_and_retracts_the_sector_it_replaces_in_the_same_write()
    {
        var model = new Model(holdsMonthlyWind: true);
        model.HoldsWhatAnEarlierRunWrote((1, "East"), (7, "EastNortheast"));
        var broker = new Broker(model);
        Winds(broker, (InJanuary, 10.0, 90.0), (InJuly, 10.0, 180.0));

        await WorkOutAsync(broker);

        var write = MonthlyWrite(broker)!.Value;
        write.GetProperty("Things").EnumerateArray().Should().BeEmpty();
        Edges(write, "Relationships").Should().Equal((Row(model, 7), Model.PrevailsFrom, model.Sectors["South"]));
        Edges(write, "Retractions").Should().Equal((Row(model, 7), Model.PrevailsFrom, model.Sectors["EastNortheast"]));
    }

    [Fact]
    public async Task A_month_whose_wind_is_no_longer_steady_has_its_sector_retracted_and_none_written()
    {
        var model = new Model(holdsMonthlyWind: true);
        model.HoldsWhatAnEarlierRunWrote((3, "North"));
        var broker = new Broker(model);
        Winds(broker, (InMarch, 4.0, 0.0), (InMarch.AddHours(1), 4.0, 180.0));

        await WorkOutAsync(broker);

        var write = MonthlyWrite(broker)!.Value;
        Edges(write, "Relationships").Should().BeEmpty();
        Edges(write, "Retractions").Should().Equal((Row(model, 3), Model.PrevailsFrom, model.Sectors["North"]));
    }

    [Fact]
    public async Task Bug10628_A_study_whose_months_were_copied_by_a_promotion_keeps_its_twelve_and_the_copy_gets_the_sector()
    {
        var model = new Model(holdsMonthlyWind: true);
        var copies = model.HoldsCopiedMonths(Model.Study, Model.MonthlyWindKind);
        var broker = new Broker(model);
        Winds(broker, (InJanuary, 10.0, 90.0));

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        var write = MonthlyWrite(broker)!.Value;
        write.GetProperty("Things").EnumerateArray().Should().BeEmpty("the study holds a copy of each month already");
        Edges(write, "Relationships").Should().Equal((copies[1], Model.PrevailsFrom, model.Sectors["East"]));
    }

    [Fact]
    public async Task A_run_that_finds_every_month_as_it_is_held_writes_no_months()
    {
        var model = new Model(holdsMonthlyWind: true);
        model.HoldsWhatAnEarlierRunWrote((1, "East"));
        var broker = new Broker(model);
        Winds(broker, (InJanuary, 10.0, 90.0));

        await WorkOutAsync(broker);

        MonthlyWrite(broker).Should().BeNull();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    [Theory]
    [InlineData("the least steadiness")]
    [InlineData("the site's offset from universal time")]
    public async Task Without_an_input_the_months_read_no_month_is_written_and_the_rest_of_the_run_is(string missing)
    {
        var broker = new Broker(new Model(holdsMonthlyWind: true));
        if (missing == "the least steadiness") broker.LeastSteadiness = null;
        else broker.UtcOffsetSeconds = null;
        Winds(broker, (InJanuary, 10.0, 90.0));

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        MonthlyWrite(broker).Should().BeNull();
        broker.DepositedAs(StomataNode.WindRoseCellReading).Should().ContainSingle();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task A_model_without_the_month_vocabulary_writes_no_month_and_warns_naming_what_it_lacks()
    {
        var broker = new Broker(new Model());
        var logger = new RecordingLogger();

        (await WorkOutAsync(broker, logger: logger)).Result.Should().Be(NodeResponse.Succeeded);

        MonthlyWrite(broker).Should().BeNull();
        logger.Logged.Where(logged => logged.Level == LogLevel.Warning && logged.Message.Contains(StomataRoles.MonthOfTheYear.Word))
            .Should().ContainSingle();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task A_model_whose_months_state_no_order_writes_no_month_and_warns_that_no_month_states_its_order()
    {
        var broker = new Broker(new Model(holdsMonthlyWind: true, monthsStateNoOrder: true));
        var logger = new RecordingLogger();

        (await WorkOutAsync(broker, logger: logger)).Result.Should().Be(NodeResponse.Succeeded);

        MonthlyWrite(broker).Should().BeNull();
        logger.Logged.Where(logged => logged.Level == LogLevel.Warning && logged.Message.Contains("prevailing wind")).Should().ContainSingle()
            .Which.Message.Should().EndWith($"the model lacks {MonthsOfTheYear.MonthsStatingEachOrder}.");
    }

    [Fact]
    public async Task A_model_holding_two_things_named_is_writes_no_month_and_warns_naming_is()
    {
        var broker = new Broker(new Model(holdsMonthlyWind: true, holdsTwoThingsNamedIs: true));
        var logger = new RecordingLogger();

        (await WorkOutAsync(broker, logger: logger)).Result.Should().Be(NodeResponse.Succeeded);

        MonthlyWrite(broker).Should().BeNull();
        logger.Logged.Where(logged => logged.Level == LogLevel.Warning && logged.Message.EndsWith($"the model lacks {PlatformPredicates.Is}.", StringComparison.Ordinal))
            .Should().ContainSingle();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task The_read_asks_for_the_month_vocabulary_and_follows_the_holding_role_from_the_study_to_the_months_already_written()
    {
        var broker = new Broker(new Model(holdsMonthlyWind: true));

        await WorkOutAsync(broker);

        var asked = broker.SnapshotsAsked.Single();
        foreach (var role in new[] { StomataRoles.MonthOfTheYear, StomataRoles.MonthlyPrevailingWind, StomataRoles.ForMonth, StomataRoles.PrevailsFrom, PlatformRoles.Holding })
            asked.Should().Contain(role.Id.ToString());
        var selector = JsonSerializer.Deserialize<SubscriptionSelector>(asked, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        selector.Traverse.Should().Contain(rule => rule.PredicateRole == PlatformRoles.Holding.Id);
        selector.Names.Should().NotContain("has");
    }

    [Fact]
    public void The_read_reaches_the_prevailing_wind_months_only_along_the_holding_role()
    {
        var selector = StomataNode.Selector(Model.Study);

        selector.BoundTypes.Should().NotContain(StomataRoles.MonthlyPrevailingWind.Id, "reading the kind whole brings in every study's months");
        selector.Ids.Should().Contain(StomataRoles.MonthlyPrevailingWind.Id, "the kind is still found through the role that binds it");
        selector.Traverse.Should().Contain(rule => rule.PredicateRole == PlatformRoles.Holding.Id);
    }

    private static readonly (double Latitude, double Longitude) FortyNineNorth = (49, 0);

    private static JsonElement? SunWrite(Broker broker) =>
        broker.Fragments.Where(fragment => fragment.GetProperty("Name").GetString()!.EndsWith("monthly sun", StringComparison.Ordinal))
            .Cast<JsonElement?>().SingleOrDefault();

    private static Guid SunRow(Model model, int month) => MonthlySuns.RowOf(Model.Site, model.Months[month]);

    private static Dictionary<string, double> SunOf(JsonElement write, Guid row) =>
        write.GetProperty("Things").EnumerateArray().Single(thing => thing.GetProperty("Id").GetGuid() == row)
            .GetProperty("Properties").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetProperty("value").GetDouble());

    [Fact]
    public async Task A_run_writes_each_months_sun_on_the_site_before_the_stamp()
    {
        var model = new Model(holdsMonthlyWind: true, holdsMonthlySun: true);
        var broker = new Broker(model) { Position = FortyNineNorth };

        (await WorkOutAsync(broker)).Result.Should().Be(NodeResponse.Succeeded);

        SunWrite(broker).Should().NotBeNull();
        var write = SunWrite(broker)!.Value;
        Edges(write, "Relationships").Should().BeEquivalentTo(Enumerable.Range(1, 12).SelectMany(month => new[]
        {
            (Model.Site, Model.Has, SunRow(model, month)), (SunRow(model, month), Model.Is, Model.MonthlySunKind),
            (SunRow(model, month), Model.ForMonth, model.Months[month]),
        }));
        var expected = SunPath.On(new DateOnly(ModelNow.Year, 6, 15), 49, 0, TimeSpan.Zero);
        SunOf(write, SunRow(model, 6)).Should().BeEquivalentTo(new Dictionary<string, double>
        {
            [MonthlySuns.NoonHeightProperty] = expected.NoonHeightDegrees,
            [MonthlySuns.SunriseBearingProperty] = expected.SunriseBearingDegrees!.Value,
            [MonthlySuns.SunsetBearingProperty] = expected.SunsetBearingDegrees!.Value,
            [MonthlySuns.SunriseHourProperty] = expected.SunriseHour!.Value,
            [MonthlySuns.SunsetHourProperty] = expected.SunsetHour!.Value,
        });
        broker.Fragments[^1].GetProperty("Things")[0].GetProperty("Id").GetGuid().Should().Be(Model.Study, "the stamp is written last");
    }

    [Fact]
    public async Task A_site_with_no_history_still_gets_its_monthly_sun()
    {
        var broker = new Broker(new Model(holdsMonthlyWind: true, holdsMonthlySun: true)) { Position = FortyNineNorth };
        broker.Series.Clear();

        await WorkOutAsync(broker);

        SunWrite(broker).Should().NotBeNull();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task A_site_with_no_position_gets_no_sun_and_still_gets_the_stamp()
    {
        var broker = new Broker(new Model(holdsMonthlyWind: true, holdsMonthlySun: true));

        await WorkOutAsync(broker);

        SunWrite(broker).Should().BeNull();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task Without_the_sites_offset_the_heights_and_bearings_are_written_and_the_hours_are_not()
    {
        var model = new Model(holdsMonthlyWind: true, holdsMonthlySun: true);
        var broker = new Broker(model) { Position = FortyNineNorth, UtcOffsetSeconds = null };

        await WorkOutAsync(broker);

        SunWrite(broker).Should().NotBeNull();
        SunOf(SunWrite(broker)!.Value, SunRow(model, 6)).Keys.Should().BeEquivalentTo(
            MonthlySuns.NoonHeightProperty, MonthlySuns.SunriseBearingProperty, MonthlySuns.SunsetBearingProperty);
    }

    [Fact]
    public async Task A_second_run_writes_no_sun_the_site_already_holds()
    {
        var model = new Model(holdsMonthlyWind: true, holdsMonthlySun: true);
        var first = new Broker(model) { Position = FortyNineNorth };
        await WorkOutAsync(first);
        SunWrite(first).Should().NotBeNull();
        model.HoldsTheSunAnEarlierRunWrote(SunWrite(first)!.Value.GetProperty("Things").EnumerateArray());
        model.HoldsTheRelationshipsAnEarlierRunWrote(Edges(SunWrite(first)!.Value, "Relationships"));
        var second = new Broker(model) { Position = FortyNineNorth };

        await WorkOutAsync(second);

        SunWrite(second).Should().BeNull();
        second.Asked.Should().NotContain(asked => asked.StartsWith("DELETE", StringComparison.Ordinal));
        Stamp(second).Should().Be(ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task Bug10628_A_site_whose_months_were_copied_by_a_promotion_keeps_its_twelve_and_the_copies_get_the_sun()
    {
        var model = new Model(holdsMonthlyWind: true, holdsMonthlySun: true);
        var copies = model.HoldsCopiedMonths(Model.Site, Model.MonthlySunKind);
        var broker = new Broker(model) { Position = FortyNineNorth };

        await WorkOutAsync(broker);

        var write = SunWrite(broker)!.Value;
        write.GetProperty("Things").EnumerateArray().Select(thing => thing.GetProperty("Id").GetGuid())
            .Should().BeEquivalentTo(copies.Values, "the site holds a copy of each month already");
        Edges(write, "Relationships").Should().BeEmpty();
    }

    [Fact]
    public async Task A_site_moved_to_where_the_sun_never_sets_in_june_loses_junes_bearings_and_hours()
    {
        var model = await AModelHoldingTheSunOfFortyNineNorthAsync();
        var moved = new Broker(model) { Position = WhereTheSunNeverSetsInJune };

        await WorkOutAsync(moved);

        SunOf(SunWrite(moved)!.Value, SunRow(model, 6)).Keys.Should().Equal(MonthlySuns.NoonHeightProperty);
        moved.Asked.Should().Contain(new[]
        {
            MonthlySuns.SunriseBearingProperty, MonthlySuns.SunsetBearingProperty, MonthlySuns.SunriseHourProperty, MonthlySuns.SunsetHourProperty,
        }.Select(property => $"DELETE /api/things/{SunRow(model, 6)}/properties/{property}"));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "The model could not take sunriseBearing")]
    [InlineData(HttpStatusCode.Forbidden, "The model refused to take sunriseBearing")]
    public async Task A_model_that_keeps_a_bearing_no_longer_known_is_logged_with_the_study_and_the_step_and_writes_no_stamp(
        HttpStatusCode answer, string words)
    {
        var model = await AModelHoldingTheSunOfFortyNineNorthAsync();
        var moved = new Broker(model) { Position = WhereTheSunNeverSetsInJune };
        moved.Instead[$"/api/things/{SunRow(model, 6)}/properties/{MonthlySuns.SunriseBearingProperty}"] = () => new HttpResponseMessage(answer);
        var logger = new RecordingLogger();

        await WorkOutAsync(moved, logger: logger);

        LoggedWithTheStudyAndTheStep(logger, words);
        Stamp(moved).Should().BeNull();
    }

    private static readonly (double Latitude, double Longitude) WhereTheSunNeverSetsInJune = (70, 20);

    private static async Task<Model> AModelHoldingTheSunOfFortyNineNorthAsync()
    {
        var model = new Model(holdsMonthlyWind: true, holdsMonthlySun: true);
        var broker = new Broker(model) { Position = FortyNineNorth };
        await WorkOutAsync(broker);
        SunWrite(broker).Should().NotBeNull();
        model.HoldsTheSunAnEarlierRunWrote(SunWrite(broker)!.Value.GetProperty("Things").EnumerateArray());
        model.HoldsTheRelationshipsAnEarlierRunWrote(Edges(SunWrite(broker)!.Value, "Relationships"));
        return model;
    }

    [Fact]
    public async Task A_model_without_the_monthly_sun_role_writes_no_sun_and_warns_naming_it()
    {
        var broker = new Broker(new Model(holdsMonthlyWind: true)) { Position = FortyNineNorth };
        var logger = new RecordingLogger();

        await WorkOutAsync(broker, logger: logger);

        SunWrite(broker).Should().BeNull();
        logger.Logged.Where(logged => logged.Level == LogLevel.Warning && logged.Message.EndsWith($"the model lacks {StomataRoles.MonthlySun.Word}.", StringComparison.Ordinal))
            .Should().ContainSingle();
        Stamp(broker).Should().Be(ModelNow.UtcDateTime);
    }

    [Fact]
    public async Task A_months_write_the_model_cannot_take_now_is_logged_with_the_study_and_the_step_and_writes_no_stamp()
    {
        var broker = new Broker(new Model(holdsMonthlyWind: true));
        Winds(broker, (InJanuary, 10.0, 90.0));
        broker.Instead["/api/model/fragment"] = () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") };
        var logger = new RecordingLogger();

        var response = await WorkOutAsync(broker, logger: logger);

        response.Result.Should().Be(NodeResponse.Succeeded);
        LoggedWithTheStudyAndTheStep(logger, "the months' prevailing wind");
        Stamp(broker).Should().BeNull();
    }

    // The broker's lists are not safe to write from two asks at once, so it answers one request at a time.
    private sealed class HeldSeriesRead
    {
        private static readonly string TemperaturePath =
            $"/api/things/{Model.Site}/properties/{StomataNode.TemperatureSeries}/observations";

        private readonly Broker _broker;
        private readonly StomataNode _node;
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Lock _oneAtATime = new();
        private int _temperatureReads;

        public HeldSeriesRead(Broker broker)
        {
            _broker = broker;
            _node = new StomataNode(
                new PerCallHttpClientFactory(MockHttpMessageHandler.ObservingCancellation(AnswerAsync)), NullLogger<StomataNode>.Instance,
                MyceliumUrl, new StatedComfort(), new LaunchToken("svc-jwt"));
        }

        public int TemperatureReads => Volatile.Read(ref _temperatureReads);

        public void Release() => _released.TrySetResult();

        public Task DisposeNodeAsync() => _node.DisposeAsync().AsTask();

        public Task<NodeResponse> AskAsync(CancellationToken requestAborted = default) =>
            _node.HandleNodeAsync(JsonDocument.Parse(
                    $$$"""{"runId":"{{{Run}}}","nodeId":"{{{Node}}}","params":{},"inputs":{"subject":"{{{Model.Study}}}"}}""").RootElement,
                    PassedOnRequestDeadline.None(requestAborted), requestAborted);

        public DateTime? Stamp()
        {
            lock (_oneAtATime)
                return StomataNodeTests.Stamp(_broker);
        }

        private async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == TemperaturePath)
            {
                Interlocked.Increment(ref _temperatureReads);
                var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await using (cancellationToken.Register(() => cancelled.TrySetResult()))
                    await Task.WhenAny(_released.Task, cancelled.Task);
                cancellationToken.ThrowIfCancellationRequested();
            }
            lock (_oneAtATime)
                return _broker.Answer(request);
        }
    }

    [Fact]
    public async Task The_node_answers_while_the_site_series_read_is_held_open_and_stamps_only_after_it_is_released()
    {
        var held = new HeldSeriesRead(new Broker(new Model()));
        try
        {
            var answer = held.AskAsync();

            await Settle.ForAsync(answer, "the node answers while the site's series read is still held open");
            answer.Result.Result.Should().Be(NodeResponse.Succeeded);
            held.Stamp().Should().BeNull("the climate is not worked out until the series is read");

            held.Release();
            await Settle.UntilAsync(() => held.Stamp() is not null, "the stamp is written once the series read is released");
        }
        finally
        {
            held.Release();
        }
    }

    [Fact]
    public async Task A_second_ask_for_the_same_study_while_the_first_is_under_way_reads_the_series_once()
    {
        var held = new HeldSeriesRead(new Broker(new Model()));
        try
        {
            var first = held.AskAsync();
            await Settle.UntilAsync(() => held.TemperatureReads == 1, "the first ask reads the site's series");

            var second = held.AskAsync();
            await Settle.UntilAsync(
                () => second.IsCompleted || held.TemperatureReads > 1, "the second ask answers, or reads the series a second time");

            held.Release();
            await Settle.ForAsync(Task.WhenAll(first, second), "both asks answer once the series read is released");
            await Settle.UntilAsync(() => held.Stamp() is not null, "the stamp is written once the series read is released");
            held.TemperatureReads.Should().Be(1, "the second ask joins the work already under way");
        }
        finally
        {
            held.Release();
        }
    }

    [Fact]
    public async Task The_stamp_is_written_when_the_request_is_aborted_after_the_node_answers()
    {
        var held = new HeldSeriesRead(new Broker(new Model()));
        using var requestAborted = new CancellationTokenSource();
        try
        {
            var answer = held.AskAsync(requestAborted.Token);
            await Settle.UntilAsync(() => answer.IsCompleted || held.TemperatureReads == 1, "the node answers, or reads the site's series");

            await requestAborted.CancelAsync();
            held.Release();

            await Settle.ForAsync(answer, "the node answers");
            await Settle.UntilAsync(() => held.Stamp() is not null, "the stamp is written though the request was aborted after the answer");
        }
        finally
        {
            held.Release();
        }
    }

    [Fact]
    public async Task Disposing_the_node_while_a_study_is_worked_out_stops_the_work_and_writes_no_stamp()
    {
        var held = new HeldSeriesRead(new Broker(new Model()));
        try
        {
            var answer = held.AskAsync();
            await Settle.UntilAsync(() => held.TemperatureReads == 1, "the node reads the site's series");

            await Settle.ForAsync(held.DisposeNodeAsync(), "disposing the node returns once the work under way has stopped");
            held.Release();

            await Settle.ForAsync(answer, "the node answers");
            held.Stamp().Should().BeNull("the work stopped before the series was read");
        }
        finally
        {
            held.Release();
        }
    }

    private static string PathOf(string asked) => asked switch
    {
        "the snapshot" => "/api/snapshots",
        "the study's inputs" => $"/api/things/{Model.Study}/properties",
        "the stamp" => "/api/model/fragment",
        _ => throw new ArgumentOutOfRangeException(nameof(asked), asked, null),
    };
}
