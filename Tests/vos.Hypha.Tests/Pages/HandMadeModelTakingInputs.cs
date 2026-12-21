using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Pages;

internal sealed class HandMadeModelTakingInputs
{
    public const string ReservoirKind = "00000000-0000-4000-8000-000000000014";
    public const string CoveredReservoirKind = "00000000-0000-4000-8000-000000000016";
    public const string NorthPond = "00000000-0000-4000-8000-000000000301";
    public const string SouthPond = "00000000-0000-4000-8000-000000000302";
    public const string EastPond = "00000000-0000-4000-8000-000000000303";
    public const string LossFractionName = "00000000-0000-4000-8000-000000000401";
    public const string PondCapacityPage = "Pond capacity";

    public const string LossFraction = "lossFraction";
    public const string Capacity = "capacityCubicMetres";
    public const string Usable = "usableCubicMetres";
    public const string Level = "levelMetres";
    public const string Headroom = "headroomCubicMetres";
    public const double HighestLossFraction = 0.5;

    private const string PageRoleId = "a18768bc-b4e7-513c-864f-842d674c1858";
    private const string PredicateRoleId = "86743302-6588-5a93-b6a5-0dde78b092c1";
    private const string PropertyNameRoleId = "a44ad23e-44ed-5992-8360-1fdabc1a6240";
    private const string IsId = "00000000-0000-4000-8000-000000000001";
    private const string BindsId = "00000000-0000-4000-8000-000000000002";
    private const string NamesPropertyOfId = "00000000-0000-4000-8000-000000000003";
    private const string RoleKind = "00000000-0000-4000-8000-000000000011";
    private const string PredicateKind = "00000000-0000-4000-8000-000000000012";
    private const string PropertyNameKind = "00000000-0000-4000-8000-000000000015";
    private const string PageKind = "00000000-0000-4000-8000-000000000013";
    private const string PondCapacityPageId = "00000000-0000-4000-8000-000000000101";

    private static readonly string s_pondCapacity = JsonSerializer.Serialize(new
    {
        title = PondCapacityPage,
        compare = new { label = "Reservoir", archetype = ReservoirKind },
        sections = new object[]
        {
            new
            {
                title = "Capacity",
                widgets = new object[] { new { type = "kpi", title = "Capacity", value = new { kind = "property", thing = "$scope", property = Capacity } } },
            },
        },
    });
    private const double PondCapacity = 100;

    private readonly Dictionary<string, double> _statedLossFraction = new() { [SouthPond] = 0.2 };
    private double _kindsLossFraction = 0.1;

    public List<(string Route, string Body)> Writes { get; } = [];
    public List<string> Reports { get; } = [];
    public int Selections { get; private set; }
    public long SequenceNumber { get; set; } = 1;
    public bool TakesReports { get; init; } = true;
    public string? RefusesWritesBecause { get; init; }
    public int? ThingsOfTheKind { get; init; }
    public bool DerivesAFigureFromAnInputOfNoDeclaredDirection { get; init; }
    public bool HoldsAKindThatOnlyInherits { get; init; }

    public void TheKindNowSupplies(double lossFraction)
    {
        _kindsLossFraction = lossFraction;
        SequenceNumber++;
    }

    public HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (TheActionKindWhereAsked(request) is { } actionKind) return actionKind;
        var path = request.RequestUri!.AbsolutePath;
        var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";

        if (request.Method == HttpMethod.Post && path == "/api/snapshots")
        {
            Selections++;
            return Json($$"""{"watermark":{{SequenceNumber}},"snapshot":{{Selection()}}}""");
        }
        if (path == "/api/operator-activity")
        {
            Reports.Add(body);
            return TakesReports ? new HttpResponseMessage(HttpStatusCode.Accepted) : Json("""{"error":"Not taken"}""", HttpStatusCode.Forbidden);
        }
        if (request.Method == HttpMethod.Get && path == "/api/things" && request.RequestUri.Query.Contains("type=Reservoir"))
        {
            var listed = Json(new JsonArray(Pond(NorthPond, "North pond"), Pond(SouthPond, "South pond")).ToJsonString());
            listed.Headers.Add("X-Total-Count", (ThingsOfTheKind ?? 2).ToString(CultureInfo.InvariantCulture));
            return listed;
        }
        if (request.Method == HttpMethod.Get && path == "/api/things" && request.RequestUri.Query.Contains("type=Covered"))
            return Json(new JsonArray(Pond(EastPond, "East pond")).ToJsonString());

        if (request.Method == HttpMethod.Post && WrittenThing(path, "/facts") is { } written) return Written(request, body, () =>
        {
            var value = JsonDocument.Parse(body).RootElement.GetProperty("Value").GetDouble();
            if (written == ReservoirKind) _kindsLossFraction = value;
            else _statedLossFraction[written] = value;
            return Json($$"""{"sequenceNumber":{{SequenceNumber}},"value":{{value.ToString(CultureInfo.InvariantCulture)}}}""", HttpStatusCode.Created);
        });

        if (request.Method == HttpMethod.Delete && WrittenThing(path, "") is { } retracted) return Written(request, body, () =>
        {
            _statedLossFraction.Remove(retracted);
            return Json($$"""{"sequenceNumber":{{SequenceNumber}},"message":"Deleted"}""");
        });

        return Json("""{"error":"Nothing answers there"}""", HttpStatusCode.NotFound);
    }

    private HttpResponseMessage Written(HttpRequestMessage request, string body, Func<HttpResponseMessage> change)
    {
        Writes.Add(($"{request.Method} {request.RequestUri!.AbsolutePath}", body));
        if (RefusesWritesBecause is not null) return Json(JsonSerializer.Serialize(new { error = RefusesWritesBecause }), HttpStatusCode.BadRequest);
        SequenceNumber++;
        return change();
    }

    private static string? WrittenThing(string path, string after)
    {
        const string things = "/api/things/";
        var ending = $"/properties/{LossFraction}{after}";
        return path.StartsWith(things, StringComparison.Ordinal) && path.EndsWith(ending, StringComparison.Ordinal)
            ? path[things.Length..^ending.Length]
            : null;
    }

    private string Selection()
    {
        var things = new JsonArray(
            Thing(PredicateRoleId, "Predicate"), Thing(PropertyNameRoleId, "PropertyName"),
            Thing(PageRoleId, "Page"), Thing(PageKind, "Page", isKind: true),
            Thing(PondCapacityPageId, PondCapacityPage, properties: new JsonObject { ["specification"] = Typed("vos.String", s_pondCapacity) }),
            Thing(IsId, "is"), Thing(BindsId, "binds"), Thing(NamesPropertyOfId, "namesPropertyOf"),
            Thing(RoleKind, "Role", isKind: true), Thing(PredicateKind, "Predicate", isKind: true), Thing(PropertyNameKind, "PropertyName", isKind: true),
            Kind(), Pond(NorthPond, "North pond"), Pond(SouthPond, "South pond"),
            Thing(LossFractionName, "Reservoir lossFraction", properties: new JsonObject
            {
                ["namedProperty"] = Typed("vos.String", LossFraction),
                ["lowest"] = Typed("vos.Double", 0.0),
                ["highest"] = Typed("vos.Double", HighestLossFraction),
                ["stepSize"] = Typed("vos.Double", 0.01),
            }));
        if (HoldsAKindThatOnlyInherits)
        {
            things.Add(CoveredReservoir());
            things.Add(Pond(EastPond, "East pond"));
        }

        var relationships = new JsonArray();
        foreach (var (subject, predicate, target) in new[]
                 {
                     (CoveredReservoirKind, IsId, ReservoirKind), (EastPond, IsId, CoveredReservoirKind),
                     (PredicateRoleId, IsId, RoleKind), (PropertyNameRoleId, IsId, RoleKind),
                     (PageRoleId, IsId, RoleKind), (PageRoleId, BindsId, PageKind), (PondCapacityPageId, IsId, PageKind),
                     (PredicateRoleId, BindsId, PredicateKind), (PropertyNameRoleId, BindsId, PropertyNameKind),
                     (IsId, IsId, PredicateKind), (BindsId, IsId, PredicateKind), (NamesPropertyOfId, IsId, PredicateKind),
                     (NorthPond, IsId, ReservoirKind), (SouthPond, IsId, ReservoirKind),
                     (LossFractionName, IsId, PropertyNameKind), (LossFractionName, NamesPropertyOfId, ReservoirKind),
                 })
        {
            if (subject is CoveredReservoirKind or EastPond && !HoldsAKindThatOnlyInherits) continue;
            relationships.Add(new JsonObject
            {
                ["Id"] = $"00000000-0000-4000-9000-{relationships.Count:D12}", ["Name"] = null, ["SubjectId"] = subject, ["PredicateId"] = predicate,
                ["TargetId"] = target, ["Properties"] = new JsonObject(), ["InheritedOverrides"] = null, ["States"] = new JsonArray(),
            });
        }

        return new JsonObject { ["things"] = things, ["relationships"] = relationships }.ToJsonString();
    }

    private JsonObject Kind()
    {
        var level = Typed("vos.Double", null);
        level["writeKind"] = "ObservationOnly";
        var kind = Thing(ReservoirKind, "Reservoir", isKind: true, properties: new JsonObject
        {
            [LossFraction] = Typed("vos.Double", _kindsLossFraction),
            [Capacity] = Typed("vos.Double", null),
            [Level] = level,
        });
        kind["DerivedProperties"] = new JsonObject
        {
            [Usable] = new JsonObject
            {
                ["Expression"] = $"{Capacity} * (1 - {LossFraction})",
                ["Reads"] = new JsonArray(Capacity, LossFraction),
                ["RisesWith"] = new JsonArray(Capacity),
                ["FallsWith"] = new JsonArray(LossFraction),
                ["Scope"] = "PerInstance",
            },
        };
        if (DerivesAFigureFromAnInputOfNoDeclaredDirection)
            kind["DerivedProperties"]![Headroom] = new JsonObject
            {
                ["Expression"] = $"{Capacity} - {Level}",
                ["Reads"] = new JsonArray(Capacity, Level),
                ["RisesWith"] = new JsonArray(Capacity),
                ["Scope"] = "PerInstance",
            };
        return kind;
    }

    private JsonObject CoveredReservoir()
    {
        var kind = Thing(CoveredReservoirKind, "Covered reservoir", isKind: true);
        if (_statedLossFraction.TryGetValue(CoveredReservoirKind, out var own))
            kind["InheritedOverrides"] = new JsonObject
            {
                [ReservoirKind] = new JsonObject
                {
                    ["SourceId"] = ReservoirKind, ["SourceName"] = "Reservoir",
                    ["Properties"] = new JsonObject { [LossFraction] = Typed("vos.Double", own) }, ["Inherited"] = null,
                },
            };
        return kind;
    }

    private JsonObject Pond(string id, string name)
    {
        var stated = new JsonObject { [Capacity] = Typed("vos.Double", PondCapacity) };
        if (_statedLossFraction.TryGetValue(id, out var own)) stated[LossFraction] = Typed("vos.Double", own);
        var lossFraction = _statedLossFraction.GetValueOrDefault(id, _kindsLossFraction);
        stated[Usable] = Typed("vos.DecimalExpression", Math.Round(PondCapacity * (1 - lossFraction), 6));

        var pond = Thing(id, name);
        pond["InheritedOverrides"] = new JsonObject
        {
            [ReservoirKind] = new JsonObject { ["SourceId"] = ReservoirKind, ["SourceName"] = "Reservoir", ["Properties"] = stated, ["Inherited"] = null },
        };
        return pond;
    }

    private static JsonObject Typed(string type, JsonNode? value) => new() { ["typeInfo"] = type, ["value"] = value };

    private static JsonObject Thing(string id, string name, bool isKind = false, JsonObject? properties = null) => new()
    {
        ["Id"] = id, ["Name"] = name, ["IsArchetype"] = isKind, ["Properties"] = properties ?? new JsonObject(),
        ["DerivedProperties"] = null, ["InheritedOverrides"] = null, ["States"] = new JsonArray(), ["Relationships"] = new JsonArray(),
    };
}
