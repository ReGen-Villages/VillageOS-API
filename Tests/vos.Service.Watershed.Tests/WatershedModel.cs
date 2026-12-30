using System.Net;
using System.Text;
using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Watershed.Services;
using vos.Service.Watershed.Terrain;

namespace vos.Service.Watershed.Tests;

public sealed class WatershedModel
{
    public static readonly Guid Binds = Guid.NewGuid();
    public static readonly Guid Is = Guid.NewGuid();
    public static readonly Guid Has = Guid.NewGuid();
    public static readonly Guid Studies = Guid.NewGuid();
    public static readonly Guid Assesses = Guid.NewGuid();
    public static readonly Guid ParcelArchetype = Guid.NewGuid();
    public static readonly Guid SlopeClassShareArchetype = Guid.NewGuid();
    public static readonly Guid AspectShareArchetype = Guid.NewGuid();
    public static readonly Guid SiteLayerFeatureArchetype = Guid.NewGuid();
    public static readonly Guid SiteStudyArchetype = Guid.NewGuid();
    public static readonly Guid Study = Guid.NewGuid();
    public static readonly Guid Site = Guid.NewGuid();
    public static readonly Guid Parcel = Guid.NewGuid();
    public static readonly Guid HeightsSource = Guid.NewGuid();
    public const string HeightsSourceName = "a heights source";
    public static readonly Guid Needs = Guid.NewGuid();
    public static readonly Guid HeightsLicence = Guid.NewGuid();
    public const string PerSecondBudgetName = "heights budget per second";
    public static readonly Guid LandCoverShareArchetype = Guid.NewGuid();
    public static readonly Guid LandCoverSource = Guid.NewGuid();
    public const string LandCoverHost = "tiles.example";
    public const string TileAddress = "https://tiles.example/land-cover/{tile}.tif";
    public static readonly int[] LandCoverCodes = [10, 20, 30, 40, 50, 60, 70, 80, 90, 95, 100];

    public static readonly (double? AtLeast, double? Below)[] SlopeClassBounds = [(0, 2), (2, 5), (5, 10), (10, 20), (20, null)];
    public static readonly double?[] AspectCentres = [0, 45, 90, 135, 180, 225, 270, 315, null];

    public static readonly Guid IsIn = Guid.NewGuid();
    public static readonly Guid AppliesIn = Guid.NewGuid();
    public static readonly Guid ForStorm = Guid.NewGuid();
    public static readonly Guid AlternativeOf = Guid.NewGuid();
    public static readonly Guid RunoffClassArchetype = Guid.NewGuid();
    public static readonly Guid RunoffClassAlternativeArchetype = Guid.NewGuid();
    public static readonly Guid DesignStormArchetype = Guid.NewGuid();
    public static readonly Guid RainfallTableArchetype = Guid.NewGuid();
    public static readonly Guid RainfallIntensityArchetype = Guid.NewGuid();
    public static readonly Guid OneInFiveYears = Guid.NewGuid();
    public static readonly Guid OneInHundredYears = Guid.NewGuid();
    public static readonly Guid Region = Guid.NewGuid();
    public static readonly Guid Country = Guid.NewGuid();
    public const long StandingWaterGridCode = 3;
    public static readonly long[] RunoffGridCodes = [0, 1, 2, StandingWaterGridCode];

    public const string HollowLeastDepth = "hollowLeastDepthMetres";

    public static readonly Dictionary<string, double> RunoffInputs = new()
    {
        ["openGroundRunoffCoefficient"] = 0.2, ["roofAndPavingRunoffCoefficient"] = 0.85, ["plantedGroundRunoffCoefficient"] = 0.15,
        ["imperviousShareOfBuiltGround"] = 0.6, ["sheetFlowManningRoughness"] = 0.05, ["channelManningRoughness"] = 0.05,
        ["shortestTimeOfConcentrationMinutes"] = 10, ["sheetFlowLengthMetres"] = 130, ["smallestOverlandSlope"] = 0.002,
        ["smallestChannelSlope"] = 0.003,
    };

    public Guid StandingWaterClass { get; private set; }
    public IReadOnlyList<Guid> SlopeClassShares { get; }
    public IReadOnlyList<Guid> AspectShares { get; }
    public IReadOnlyList<Guid> SlopeClassTerms { get; }
    public IReadOnlyList<Guid> AspectTerms { get; }

    private readonly Dictionary<Guid, SnapshotThing> _things = [];
    private readonly List<SnapshotRelationship> _edges = [];

    public WatershedModel(IReadOnlyList<Position>? border, bool bindsAHeightsSource = true, string hasName = "has")
    {
        foreach (var (id, name) in new[]
                 {
                     (Binds, RoleBindings.BindsPredicateName), (Is, "is"), (Has, hasName), (Studies, "studies"), (Assesses, "assesses"),
                     (Needs, "needs"),
                 })
            Thing(id, name);
        Bind(PlatformRoles.Holding, Has);
        Bind(PlatformRoles.Licence, Needs);
        Thing(ParcelArchetype, "Parcel", isArchetype: true);
        Thing(SlopeClassShareArchetype, "SlopeClassShare", isArchetype: true);
        Thing(AspectShareArchetype, "AspectShare", isArchetype: true);
        Bind(LandIntakeRoles.StudiedSite, Studies);
        Bind(LandIntakeRoles.Assesses, Assesses);
        Bind(LandIntakeRoles.Parcel, ParcelArchetype);
        Bind(LandIntakeRoles.SlopeClassShare, SlopeClassShareArchetype);
        Bind(LandIntakeRoles.AspectShare, AspectShareArchetype);
        Thing(SiteLayerFeatureArchetype, "SiteLayerFeature", isArchetype: true);
        Bind(LandIntakeRoles.SiteLayerFeature, SiteLayerFeatureArchetype);
        Thing(HeightsSource, HeightsSourceName);
        if (bindsAHeightsSource) Bind(LandIntakeRoles.BorderElevation, HeightsSource);
        Thing(HeightsLicence, "heights source terms");
        Relate(HeightsSource, Needs, HeightsLicence);
        HoldsHeightsBudgets((PerSecondBudgetName, 1, 1), ("heights budget per day", 1000, 86400));

        Thing(SiteStudyArchetype, "SiteStudy", isArchetype: true);
        Bind(LandIntakeRoles.SiteStudy, SiteStudyArchetype);
        States(SiteStudyArchetype, HollowLeastDepth, 0.5);
        Thing(Study, "Willow Bend Site Study");
        Relate(Study, Is, SiteStudyArchetype);
        Thing(Site, "Willow Bend");
        Thing(Parcel, "Willow Bend Parcel-01", properties: border is null ? new() : new()
        {
            ["boundary"] = new(JsonSerializer.SerializeToElement(GeoJsonOf(border)), "vos.GeoJson", "Fact"),
        });
        Relate(Study, Studies, Site);
        Relate(Site, Has, Parcel);
        Relate(Parcel, Is, ParcelArchetype);

        SlopeClassTerms = [.. SlopeClassBounds.Select((bounds, order) => Term($"slope class {order}", new()
        {
            ["atLeastPercent"] = bounds.AtLeast, ["belowPercent"] = bounds.Below,
        }))];
        AspectTerms = [.. AspectCentres.Select((centre, order) => Term($"aspect {order}", new() { ["centreDegrees"] = centre }))];
        SlopeClassShares = [.. SlopeClassTerms.Select(term => Share(SlopeClassShareArchetype, term))];
        AspectShares = [.. AspectTerms.Select(term => Share(AspectShareArchetype, term))];
    }

    public bool DropsObservations { get; set; }

    public HttpStatusCode SnapshotStatus { get; set; } = HttpStatusCode.OK;

    public Action OnSnapshot { get; set; } = () => { };

    public HttpStatusCode HeightsStatus { get; set; } = HttpStatusCode.OK;

    public HttpStatusCode ObservationsStatus { get; set; } = HttpStatusCode.OK;

    public HttpStatusCode FragmentStatus { get; set; } = HttpStatusCode.OK;

    public static readonly DateTimeOffset ModelNow = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    public HttpStatusCode TimeStatus { get; set; } = HttpStatusCode.OK;

    public TimeSpan ClockMovesOnOnceTheStudyIsRead { get; set; }

    public Func<Position, double> HeightAt { get; set; } = point => 1000 * point.Latitude;

    public List<string> Asked { get; } = [];

    public List<double> Answered { get; } = [];

    public List<(Guid Thing, Dictionary<string, JsonElement> Values)> Observed { get; } = [];

    public List<JsonElement> Fragments { get; } = [];

    public int HeightCalls => Asked.Count(asked => asked.StartsWith("heights", StringComparison.Ordinal));

    public IReadOnlyList<Guid> LandCoverShares { get; private set; } = [];

    public Dictionary<string, byte[]> LandCoverTiles { get; } = [];

    public HttpStatusCode LandCoverStatus { get; set; } = HttpStatusCode.PartialContent;

    public bool LandCoverUnreachable { get; set; }

    public int LandCoverCalls => Asked.Count(asked => asked.StartsWith("land cover", StringComparison.Ordinal));

    public Guid LandCoverShareOf(int code) => LandCoverShares[Array.IndexOf(LandCoverCodes, code)];

    public void CoversLand(bool bindsTheRaster)
    {
        Thing(LandCoverShareArchetype, "LandCoverShare", isArchetype: true);
        Bind(LandIntakeRoles.LandCoverShare, LandCoverShareArchetype);
        Thing(LandCoverSource, "a land cover source", properties: new()
        {
            ["tileAddress"] = new(JsonSerializer.SerializeToElement(TileAddress), "vos.String", "Fact"),
        });
        if (bindsTheRaster) Bind(LandIntakeRoles.LandCoverRaster, LandCoverSource);
        LandCoverShares = [.. LandCoverCodes.Select(code => Share(LandCoverShareArchetype, Term($"land cover {code}", new() { ["worldCoverCode"] = code })))];
    }

    public List<string> SnapshotsAsked { get; } = [];

    public bool AskedForTheHeightsBudgets =>
        SnapshotsAsked.Any(selector => selector.Contains(PlatformRoles.Licence.Id.ToString(), StringComparison.Ordinal));

    public bool AskedForTheSiteStudyKind =>
        SnapshotsAsked.Any(selector => selector.Contains(LandIntakeRoles.SiteStudy.Id.ToString(), StringComparison.Ordinal));

    public void HoldsHeightsBudgets(params (string Name, long? RequestCount, long? WindowSeconds)[] budgets)
    {
        foreach (var held in _edges.Where(edge => edge.SubjectId == HeightsLicence && edge.PredicateId == Has).ToList())
        {
            _edges.Remove(held);
            _things.Remove(held.TargetId);
        }
        foreach (var (name, requestCount, windowSeconds) in budgets)
        {
            var id = Guid.NewGuid();
            var stated = new Dictionary<string, SnapshotProperty>();
            if (requestCount is { } count) stated["requestCount"] = new(JsonSerializer.SerializeToElement(count), "vos.LongInteger", "Fact");
            if (windowSeconds is { } seconds) stated["windowSeconds"] = new(JsonSerializer.SerializeToElement(seconds), "vos.LongInteger", "Fact");
            Thing(id, name, properties: stated);
            Relate(HeightsLicence, Has, id);
        }
    }

    public void Holds(Guid thing, string property, object value) =>
        _things[thing].Properties[property] = new SnapshotProperty(JsonSerializer.SerializeToElement(value), null, "Observation");

    public void StatesBoundary(string stated) =>
        _things[Parcel].Properties["boundary"] = new SnapshotProperty(JsonDocument.Parse(stated).RootElement.Clone(), "vos.GeoJson", "Fact");

    public void States(Guid thing, string property, double value) =>
        _things[thing].Properties[property] = new SnapshotProperty(JsonSerializer.SerializeToElement(value), "vos.Double", "Fact");

    public void Unstates(Guid thing, string property) => _things[thing].Properties.Remove(property);

    public void StatesTheRunoffInputsOnTheSiteStudyKindOnly()
    {
        foreach (var (property, value) in RunoffInputs)
        {
            Unstates(Study, property);
            States(SiteStudyArchetype, property, value);
        }
    }

    public void HoldsRunoffVocabulary(bool siteIsInAPlace = true, bool holdsRunoffClasses = true)
    {
        foreach (var (id, name) in new[] { (IsIn, "isIn"), (AppliesIn, "appliesIn"), (ForStorm, "forStorm"), (AlternativeOf, "alternativeOf") })
            Thing(id, name);
        Bind(LandIntakeRoles.PlaceNesting, IsIn);
        Bind(LandIntakeRoles.AppliesIn, AppliesIn);
        Bind(LandIntakeRoles.ForStorm, ForStorm);
        Bind(LandIntakeRoles.AlternativeOf, AlternativeOf);
        foreach (var (id, name, role) in new[]
                 {
                     (RunoffClassArchetype, "RunoffClass", LandIntakeRoles.RunoffClass),
                     (RunoffClassAlternativeArchetype, "RunoffClassAlternative", LandIntakeRoles.RunoffClassAlternative),
                     (DesignStormArchetype, "DesignStorm", LandIntakeRoles.DesignStorm),
                     (RainfallTableArchetype, "RainfallTable", LandIntakeRoles.RainfallTable),
                     (RainfallIntensityArchetype, "RainfallIntensity", LandIntakeRoles.RainfallIntensity),
                 })
        {
            Thing(id, name, isArchetype: true);
            Bind(role, id);
        }
        foreach (var (id, name, years, multiplier) in new[] { (OneInFiveYears, "one in five", 5L, 1.0), (OneInHundredYears, "one in a hundred", 100L, 1.25) })
        {
            Thing(id, name);
            _things[id].Properties["returnPeriodYears"] = new SnapshotProperty(JsonSerializer.SerializeToElement(years), "vos.LongInteger", "Fact");
            States(id, "runoffCoefficientMultiplier", multiplier);
            Relate(id, Is, DesignStormArchetype);
        }

        Thing(Region, "a region");
        Thing(Country, "a country");
        Relate(Region, IsIn, Country);
        if (siteIsInAPlace) Relate(Site, IsIn, Region);

        if (holdsRunoffClasses)
        {
            RunoffClass("no runoff", 1, 0, new());
            RunoffClass("shallow runoff", 2, 1, new() { ["shareOfLargestFlowAtLeast"] = 0.05, ["catchmentAboveCells"] = 1.5 });
            var flowPath = RunoffClass("flow path", 3, 2, new() { ["shareOfLargestFlowAtLeast"] = 0.05, ["catchmentAboveCells"] = 1.5 });
            foreach (var (name, condition) in new[] { ("deeper", "flowDepthAboveMetres"), ("faster", "depthTimesVelocityAboveSquareMetresPerSecond") })
            {
                var alternative = Guid.NewGuid();
                Thing(alternative, $"flow path {name}");
                States(alternative, condition, 0.3);
                Relate(alternative, Is, RunoffClassAlternativeArchetype);
                Relate(alternative, AlternativeOf, flowPath);
            }
            StandingWaterClass = RunoffClass(
                "standing water", 4, StandingWaterGridCode, new() { ["hollowAtLeastMetres"] = 0.5, ["standingWaterAtLeastMetres"] = 0.05 });
        }

        foreach (var (property, value) in RunoffInputs) States(Study, property, value);
    }

    public IReadOnlyList<(Guid Intensity, Guid Storm)> HoldsRainTable(double millimetresPerHour, double? appliesEastOfLongitude = null, Guid? appliesIn = null)
    {
        List<(Guid Intensity, Guid Storm)> held = [];
        var table = Guid.NewGuid();
        Thing(table, $"a rain table of {millimetresPerHour} mm/h");
        if (appliesEastOfLongitude is { } longitude) States(table, "appliesEastOfLongitude", longitude);
        Relate(table, Is, RainfallTableArchetype);
        Relate(table, AppliesIn, appliesIn ?? Region);
        foreach (var storm in new[] { OneInFiveYears, OneInHundredYears })
        foreach (var minutes in new[] { 5.0, 1440 })
        {
            var intensity = Guid.NewGuid();
            Thing(intensity, $"{millimetresPerHour} mm/h over {minutes} minutes");
            States(intensity, "durationMinutes", minutes);
            States(intensity, "millimetresPerHour", millimetresPerHour);
            Relate(intensity, Is, RainfallIntensityArchetype);
            Relate(table, Has, intensity);
            Relate(intensity, ForStorm, storm);
            held.Add((intensity, storm));
        }
        return held;
    }

    // 6 hectares of roofs and paving and 4 hectares of planted ground drain to the basin, and the study's storm is that of 1 in 5 years.
    public void HoldsADrawnVillage()
    {
        var usesRainfallTable = Guid.NewGuid();
        Thing(usesRainfallTable, "usesRainfallTable");
        Bind(StormBasinReading.UsesRainfallTable, usesRainfallTable);
        _things[Study].Properties["layoutWorkedOutAt"] = new SnapshotProperty(JsonSerializer.SerializeToElement(ModelNow.AddMinutes(-5)), "vos.DateTime", "Fact");
        foreach (var (property, value) in new[]
                 {
                     ("landDrainingToTheStormBasinSquareMetres", 100_000d), ("roofAndPavingDrainingToTheStormBasinSquareMetres", 60_000),
                     ("stormReturnPeriodYears", 5), ("groundSlopeAboveTheVillagePercent", 1), ("openGroundFlowPathPerSideOfTheLand", 1.4),
                     ("stormStorageOversizeFactor", 1.05),
                 })
            States(Study, property, value);
    }

    public IReadOnlyList<Guid> RainTablesUsed =>
    [
        .. _edges.Where(edge => edge.SubjectId == Study && _things.GetValueOrDefault(edge.PredicateId)?.Name == "usesRainfallTable").Select(edge => edge.TargetId),
    ];

    public JsonElement? OnTheStudy(string property) =>
        _things[Study].StatedValue(property) is { Value.ValueKind: not JsonValueKind.Null } stated ? stated.Value : null;

    private Guid RunoffClass(string name, long order, long gridCode, Dictionary<string, double> conditions)
    {
        var id = Guid.NewGuid();
        Thing(id, name);
        _things[id].Properties["order"] = new SnapshotProperty(JsonSerializer.SerializeToElement(order), "vos.LongInteger", "Fact");
        _things[id].Properties["gridCode"] = new SnapshotProperty(JsonSerializer.SerializeToElement(gridCode), "vos.LongInteger", "Fact");
        foreach (var (condition, value) in conditions) States(id, condition, value);
        Relate(id, Is, RunoffClassArchetype);
        return id;
    }

    public void DeclaresBeneathANarrowerKind(Guid member, Guid kind)
    {
        var narrower = Guid.NewGuid();
        Thing(narrower, $"Narrower{_things[kind].Name}", isArchetype: true);
        Relate(narrower, Is, kind);
        _edges.RemoveAll(edge => edge.SubjectId == member && edge.PredicateId == Is && edge.TargetId == kind);
        Relate(member, Is, narrower);
    }

    public Guid HoldsAShareOfAnotherKind()
    {
        var archetype = Guid.NewGuid();
        Thing(archetype, "AnotherShare", isArchetype: true);
        return Share(archetype, Term("another term", new() { ["atLeastPercent"] = 0 }));
    }

    public Guid HoldsALayerFeature(string geometry) => HoldsAShape(SiteLayerFeatureArchetype, geometry);

    public Guid HoldsAShapeOfAnotherKind(string geometry)
    {
        var archetype = Guid.NewGuid();
        Thing(archetype, "AnotherShape", isArchetype: true);
        return HoldsAShape(archetype, geometry);
    }

    private Guid HoldsAShape(Guid archetype, string geometry)
    {
        var id = Guid.NewGuid();
        Thing(id, $"Willow Bend shape {id}", properties: new()
        {
            ["geometry"] = new(JsonDocument.Parse(geometry).RootElement.Clone(), "vos.GeoJson", "Fact"),
        });
        Relate(id, Is, archetype);
        Relate(Site, Has, id);
        return id;
    }

    public HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (request.RequestUri.Host == LandCoverHost)
            return LandCoverAnswer(Path.GetFileNameWithoutExtension(path), request.Headers.Range!.Ranges.Single());
        var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
        if (path == "/api/snapshots")
        {
            Asked.Add("snapshot");
            SnapshotsAsked.Add(body ?? "");
            OnSnapshot();
            return SnapshotStatus == HttpStatusCode.OK ? Json(Snapshot()) : new HttpResponseMessage(SnapshotStatus);
        }
        if (path == $"/api/endpoints/{OutsideCalls.FetcherSubdomain}")
        {
            Asked.Add("heights");
            if (HeightsStatus != HttpStatusCode.OK) return new HttpResponseMessage(HeightsStatus);
            var asked = JsonDocument.Parse(body!).RootElement;
            var heights = asked.GetProperty("addressParameters").GetProperty("locations").GetString()!.Split('|')
                .Select(pair => pair.Split(',').Select(part => double.Parse(part, System.Globalization.CultureInfo.InvariantCulture)).ToArray())
                .Select(parts => HeightAt(new Position(parts[0], parts[1]))).ToArray();
            Answered.AddRange(heights);
            return Json(new { results = heights.Select(height => new { elevation = height }), status = "OK" });
        }
        if (path.StartsWith("/api/things/", StringComparison.Ordinal) && path.EndsWith("/observations", StringComparison.Ordinal))
        {
            var thing = Guid.Parse(path.Split('/')[3]);
            Asked.Add($"observations {thing}");
            if (ObservationsStatus != HttpStatusCode.OK) return new HttpResponseMessage(ObservationsStatus) { Content = new StringContent("refused") };
            var values = JsonDocument.Parse(body!).RootElement.EnumerateArray()
                .ToDictionary(item => item.GetProperty("property").GetString()!, item => item.GetProperty("value").Clone());
            Observed.Add((thing, values));
            if (!DropsObservations)
                foreach (var (property, value) in values)
                    _things[thing].Properties[property] = new SnapshotProperty(value, null, "Observation");
            return new HttpResponseMessage(HttpStatusCode.Accepted) { Content = new StringContent($$"""{"accepted":{{values.Count}}}""", Encoding.UTF8, "application/json") };
        }
        if (path == "/api/time")
        {
            var now = Asked.Contains("snapshot") ? ModelNow + ClockMovesOnOnceTheStudyIsRead : ModelNow;
            Asked.Add("time");
            return TimeStatus == HttpStatusCode.OK ? Json(new { now, rate = 60.0 }) : new HttpResponseMessage(TimeStatus);
        }
        if (path == "/api/model/fragment")
        {
            Asked.Add("fragment");
            if (FragmentStatus != HttpStatusCode.OK) return new HttpResponseMessage(FragmentStatus) { Content = new StringContent("refused") };
            Fragments.Add(JsonDocument.Parse(body!).RootElement.Clone());
            Apply(Fragments[^1]);
            return Json(new { });
        }
        if (path == $"/api/things/{Study}/properties")
            return Json(_things[Study].Properties.ToDictionary(property => property.Key, property => new { property.Value.Value }));
        throw new InvalidOperationException($"unexpected request to {path}");
    }

    private void Apply(JsonElement fragment)
    {
        foreach (var thing in fragment.GetProperty("Things").EnumerateArray())
        foreach (var property in thing.GetProperty("Properties").EnumerateObject())
            _things[thing.GetProperty("Id").GetGuid()].Properties[property.Name] = new SnapshotProperty(property.Value.GetProperty("value"), null, "Fact");

        if (!fragment.TryGetProperty("Retractions", out var retractions)) return;
        foreach (var edge in retractions.Deserialize<List<RelationshipEnds>>()!)
            _edges.RemoveAll(held => held.SubjectId == edge.Subject && held.PredicateId == edge.Predicate && held.TargetId == edge.Target);
        foreach (var edge in fragment.GetProperty("Relationships").Deserialize<List<RelationshipEnds>>()!) Relate(edge.Subject, edge.Predicate, edge.Target);
    }

    private HttpResponseMessage LandCoverAnswer(string tile, System.Net.Http.Headers.RangeItemHeaderValue range)
    {
        Asked.Add($"land cover {tile} {range.From}-{range.To}");
        if (LandCoverUnreachable) throw new HttpRequestException("the land cover source could not be reached");
        if (LandCoverStatus != HttpStatusCode.PartialContent) return new HttpResponseMessage(LandCoverStatus);
        if (!LandCoverTiles.TryGetValue(tile, out var file)) return new HttpResponseMessage(HttpStatusCode.NotFound);
        var start = (int)Math.Min(range.From!.Value, file.Length);
        var end = (int)Math.Min(range.To!.Value + 1, file.Length);
        return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(file[start..end]) };
    }

    private SnapshotReadResult Snapshot() => new(1, new SnapshotDocument(1, [.. _things.Values], [.. _edges]));

    private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json"),
    };

    private static string GeoJsonOf(IReadOnlyList<Position> corners) => JsonSerializer.Serialize(new
    {
        type = "Polygon",
        coordinates = new[] { corners.Append(corners[0]).Select(corner => new[] { corner.Longitude, corner.Latitude }).ToArray() },
    });

    private Guid Term(string name, Dictionary<string, double?> numbers)
    {
        var id = Guid.NewGuid();
        Thing(id, name, properties: numbers.Where(number => number.Value is not null).ToDictionary(
            number => number.Key, number => new SnapshotProperty(JsonSerializer.SerializeToElement(number.Value!.Value), "vos.Double", "Fact")));
        return id;
    }

    private Guid Share(Guid archetype, Guid term)
    {
        var id = Guid.NewGuid();
        Thing(id, $"Willow Bend share of {_things[term].Name}");
        Relate(id, Is, archetype);
        Relate(id, Assesses, term);
        Relate(Site, Has, id);
        return id;
    }

    private void Thing(Guid id, string name, bool isArchetype = false, Dictionary<string, SnapshotProperty>? properties = null) =>
        _things[id] = new SnapshotThing(id, name, isArchetype, properties ?? [], null, [], null);

    private void Bind(Role role, Guid bound)
    {
        Thing(role.Id, role.Word);
        Relate(role.Id, Binds, bound);
    }

    private void Relate(Guid subject, Guid predicate, Guid target) =>
        _edges.Add(new SnapshotRelationship(Guid.NewGuid(), null, subject, predicate, target, [], null, []));
}
