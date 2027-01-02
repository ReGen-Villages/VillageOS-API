using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using FluentAssertions;
using vos.Hypha.Registry;
using vos.Hypha.Tools.Process;
using static vos.Hypha.Tests.AThingsRelationshipsAreListedAndWalkedTests;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

internal sealed record WriteSent(string Method, string Path, JsonNode? Body);

internal sealed class AModelTakingChanges
{
    public const string ContactsAddress = "rowan.ashdown@example.org";
    public const string WhyItChanges = "the survey was redone";

    private readonly AModelHeld _held = new();
    private readonly HashSet<Guid> _kinds = [];
    private readonly Dictionary<Guid, (Guid Subject, Guid Predicate, Guid Target)> _ends = [];
    private readonly Dictionary<(Guid Holder, string Property), string> _properties = [];
    private readonly Dictionary<(Guid Holder, string Name), (string Condition, string? Bounds)> _ranges = [];
    private readonly HashSet<(Guid Thing, string Condition)> _met = [];
    private readonly Dictionary<(Guid Holder, string Property), string> _historyKept = [];
    private readonly Guid _rangeKind;
    private readonly Guid _judges;
    private readonly Guid _watches;
    private readonly Guid _gaugeConnection;
    private readonly Guid _connectionKind;
    private readonly Guid _notifies;

    public Guid IsPredicate => _held.Is;
    public Guid SpringKind { get; }
    public Guid Contains { get; }
    public Guid Feeds { get; }
    public Guid Reads { get; }
    public Guid CallRecord { get; }
    public Guid StateRecord { get; }
    public Guid Hillside { get; }
    public Guid Reservoir { get; }
    public Guid Spring { get; }
    public Guid Gauge { get; }
    public Guid Contact { get; }
    public Guid SpringFeedsReservoir { get; }
    public Guid ContactOfTheSpring { get; }

    public const string AConditionThePlatformCannotRead = "flow <";

    public List<Guid> Judged { get; } = [];
    public List<Guid> Group { get; } = [];
    public bool IgnoresThatAPreviewWasAskedFor { get; set; }
    public List<WriteSent> Writes { get; } = [];
    public Guid IdentifierGiven { get; } = Guid.NewGuid();
    public List<JsonNode> Reported { get; } = [];
    public Func<WriteSent, HttpResponseMessage?> Refusing { get; set; } = _ => null;
    public string Declarations { get; set; } = """{"ReaderCategoriesSearched":[],"Properties":[],"Predicates":[],"Archetypes":[]}""";

    public AModelTakingChanges()
    {
        var binds = _held.Thing("binds");
        SpringKind = Kind("Spring");
        var reservoirKind = Kind("Reservoir");
        var contactKind = Kind("Contact");
        _connectionKind = Kind("Connection");
        var serviceKind = Kind("Service");
        Contains = _held.Thing("contains");
        Feeds = _held.Thing("feeds");
        Reads = _held.Thing("reads");
        CallRecord = _held.Thing("hasCall");
        StateRecord = _held.Thing("isInState");
        _notifies = _held.Thing("notifies");
        var runsOn = _held.Thing("runsOn");
        Relate(_held.Thing("personalDetail", PersonalDetails.Role), binds, contactKind);
        Relate(_held.Thing("connection", ServiceCalls.ConnectionRole), binds, _connectionKind);
        Relate(_held.Thing("service", ServiceCalls.ServiceRole), binds, serviceKind);
        Relate(_held.Thing("callRecord", ServiceCalls.CallRecordRole), binds, CallRecord);
        Relate(_held.Thing("stateRecord", new Guid("100fdd31-d006-5024-b3d2-9a59dd8d2d64")), binds, StateRecord);
        Relate(_held.Thing("notifiedConnection", ServiceCalls.NotifiedConnectionRole), binds, _notifies);

        _gaugeConnection = _held.Thing("Gauge connection");
        var gaugeService = _held.Thing("Gauge service");
        Relate(_gaugeConnection, _held.Is, _connectionKind);
        Relate(gaugeService, _held.Is, serviceKind);
        Relate(_gaugeConnection, runsOn, gaugeService);
        Relate(Reads, _notifies, _gaugeConnection);

        _rangeKind = Kind("Range");
        _judges = _held.Thing("judges");
        _watches = _held.Thing("watches");
        Relate(_held.Thing("range", new Guid("c081de17-c325-55b7-99ca-16fb835ae545")), binds, _rangeKind);
        Relate(_held.Thing("judgedThing", new Guid("63d59765-a9b7-53b8-8a2b-0de3899add18")), binds, _judges);
        Relate(_held.Thing("stateWatch", new Guid("03590900-eb28-55bf-9731-e9a0c03dce82")), binds, _watches);
        Relate(_held.Thing("serviceOfAConnection", new Guid("8d474436-c6b3-565d-901f-5ef043ee6fb5")), binds, runsOn);

        Hillside = _held.Thing("Hillside");
        Reservoir = _held.Thing("North reservoir");
        Spring = _held.Thing("Spring 1");
        Gauge = _held.Thing("Gauge 1");
        Contact = _held.Thing(ContactsAddress);
        Relate(Reservoir, _held.Is, reservoirKind);
        Relate(Spring, _held.Is, SpringKind);
        Relate(Contact, _held.Is, contactKind);
        Relate(Hillside, Contains, Spring);
        SpringFeedsReservoir = Relate(Spring, Feeds, Reservoir);
        ContactOfTheSpring = Relate(Spring, _held.Thing("lookedAfterBy"), Contact);
    }

    private Guid Kind(string name)
    {
        var kind = _held.Thing(name);
        _kinds.Add(kind);
        return kind;
    }

    public Guid Thing(string name, Guid? kind = null)
    {
        var thing = _held.Thing(name);
        if (kind is { } ofIt) Relate(thing, _held.Is, ofIt);
        return thing;
    }

    public Guid Relate(Guid subject, Guid predicate, Guid target)
    {
        var id = _held.Relate(subject, predicate, target);
        _ends[id] = (subject, predicate, target);
        return id;
    }

    public void DeclareAPredicateCallingAConnectionWithoutAService(string predicate, string connection) =>
        Relate(Thing(predicate), _notifies, Thing(connection, _connectionKind));

    public void Hold(Guid holder, string property, string value, string type, bool inherited = false) =>
        _properties[(holder, property)] =
            $$"""{"Path":"{{property}}","Value":{{value}},"Type":"{{type}}","IsInherited":{{(inherited ? "true" : "false")}},"InheritedFrom":null}""";

    public void KeepHistory(Guid holder, string property, string mode) =>
        _historyKept[(holder, property)] =
            $$"""{"PropertyName":"{{property}}","Mode":"{{mode}}","RingBufferCapacity":100,"RingBufferCount":0,"SampleRate":10,"SampleSeconds":60}""";

    public Guid HoldCall(string state, bool startedByAState = true)
    {
        var record = startedByAState ? Relate(Spring, CallRecord, _gaugeConnection) : Relate(Gauge, Reads, Reservoir);
        Hold(record, "__CallState", $"\"{state}\"", "vos.String");
        Hold(record, "__CallAttempts", "3", "vos.Integer");
        Hold(record, "__CallLastError", "\"the gauge did not answer\"", "vos.String");
        return record;
    }

    public void HoldRange(Guid holder, string name, string condition, string? bounds = null) => _ranges[(holder, name)] = (condition, bounds);

    public void Meets(Guid thing, params string[] conditions) => _met.UnionWith(conditions.Select(condition => (thing, condition)));

    public Guid DeclareRange(string name, Guid judged, bool watchedByTheGauge = false)
    {
        var declaring = Thing(name, _rangeKind);
        Relate(declaring, _judges, judged);
        if (watchedByTheGauge) Relate(_gaugeConnection, _watches, declaring);
        return declaring;
    }

    public Task<ServerUnderTest> ServerAsync(string role = "editor") =>
        StartAsync(MyceliumFor(() => role, request => Answer(request) ?? new HttpResponseMessage(HttpStatusCode.NotFound)));

    private HttpResponseMessage? Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path == "/api/ranges/validate") return Validated(request);
        if (path.EndsWith("/criteria/verdicts")) return Verdicts(Guid.Parse(path.Split('/')[^3]), request);
        if (path == "/api/model/prune" && !IgnoresThatAPreviewWasAskedFor && AsksForAPreview(request)) return Json(GroupShown().ToJsonString());
        if (request.Method != HttpMethod.Get && path != "/api/snapshots") return Written(request, path);
        if (path.Split('/') is [_, _, _, var keeping, "properties", var kept, "mode"])
            return _historyKept.TryGetValue((Guid.Parse(keeping), kept), out var mode) ? Json(mode) : null;
        if (path.EndsWith("/ranges")) return Json(RangesOf(Guid.Parse(path.Split('/')[^2]), ofAThing: path.StartsWith("/api/things/")).ToJsonString());

        var asked = HttpUtility.ParseQueryString(request.RequestUri.Query);
        if (path == "/api/model/declarations") return Json($$"""{"Declarations":{{Declarations}}}""");
        if (path == "/api/things" && asked["type"] is not null && asked["nameContains"] is { } part)
            return Json(new JsonArray([.. OfTheKind(asked["type"]!).Where(thing => thing["Name"]!.GetValue<string>().Contains(part))]).ToJsonString());
        if (path == "/api/things" && asked["type"] is { } kind)
        {
            var members = OfTheKind(kind);
            var listed = Json(new JsonArray([.. members.Take(int.Parse(asked["limit"]!))]).ToJsonString());
            listed.Headers.Add("X-Total-Count", members.Count.ToString());
            return listed;
        }
        if (path.Split("/properties/by-path/") is [var holder, var property])
            return Guid.TryParse(holder.Split('/')[^1], out var id) && _properties.TryGetValue((id, property), out var value) ? Json(value) : null;
        if (path.StartsWith("/api/relationships/")) return Relationship(Guid.Parse(path.Split('/')[^1]));
        if (path.StartsWith("/api/things/") && Guid.TryParse(path.Split('/')[^1], out var one) && _kinds.Contains(one))
        {
            var answered = JsonNode.Parse(_held.Answer(request)!.Content.ReadAsStringAsync().Result)!;
            answered["IsArchetype"] = true;
            return Json(answered.ToJsonString());
        }
        return _held.Answer(request);
    }

    private static bool AsksForAPreview(HttpRequestMessage request) =>
        JsonNode.Parse(request.Content!.ReadAsStringAsync().Result)!["Preview"]?.GetValue<bool>() == true;

    public JsonObject GroupShown() => new()
    {
        ["group"] = new JsonArray([.. Group.Select(member => (JsonNode)new JsonObject { ["id"] = member.ToString(), ["name"] = NameOf(member) })]),
    };

    private static HttpResponseMessage Validated(HttpRequestMessage request)
    {
        var readable = JsonNode.Parse(request.Content!.ReadAsStringAsync().Result)!["Criteria"]!.GetValue<string>() != AConditionThePlatformCannotRead;
        return Json(new JsonObject { ["isValid"] = readable, ["error"] = readable ? null : "A value is missing after <." }.ToJsonString());
    }

    private HttpResponseMessage Verdicts(Guid thing, HttpRequestMessage request)
    {
        Judged.Add(thing);
        var conditions = JsonNode.Parse(request.Content!.ReadAsStringAsync().Result)!["Texts"]!.AsArray().Select(text => text!.GetValue<string>());
        return Json(new JsonObject
        {
            ["verdicts"] = new JsonArray([.. conditions.Select(condition => (JsonNode)(_met.Contains((thing, condition)) ? "holds" : "doesNotHold"))]),
        }.ToJsonString());
    }

    private JsonObject RangesOf(Guid holder, bool ofAThing)
    {
        var answered = new JsonObject { ["OwnRanges"] = OwnRangesOf(holder) };
        if (ofAThing) answered["InheritedRanges"] = InheritedRangesOf(holder);
        return answered;
    }

    private JsonArray OwnRangesOf(Guid holder) =>
    [
        .. _ranges.Where(held => held.Key.Holder == holder).Select(held => new JsonObject
        {
            ["Name"] = held.Key.Name, ["Criteria"] = held.Value.Condition,
            ["Bindings"] = held.Value.Bounds is { } bounds
                ? new JsonArray(new JsonObject { ["PropertyName"] = "flow", ["BoundsDescription"] = bounds })
                : new JsonArray(),
        }),
    ];

    private JsonArray InheritedRangesOf(Guid holder) =>
    [
        .. _ends.Values.Where(end => end.Subject == holder && end.Predicate == _held.Is).Select(end => new JsonObject
        {
            ["SourceName"] = NameOf(end.Target), ["Ranges"] = OwnRangesOf(end.Target), ["Inherited"] = InheritedRangesOf(end.Target),
        }),
    ];

    private string NameOf(Guid thing)
    {
        using var reading = new HttpRequestMessage(HttpMethod.Get, $"{MyceliumUrl}/api/things/{thing}");
        return JsonNode.Parse(_held.Answer(reading)!.Content.ReadAsStringAsync().Result)!["Name"]!.GetValue<string>();
    }

    private List<JsonNode> OfTheKind(string kind)
    {
        using var listing = new HttpRequestMessage(HttpMethod.Get, $"{MyceliumUrl}/api/things?type={Uri.EscapeDataString(kind)}");
        return [.. JsonNode.Parse(_held.Answer(listing)!.Content.ReadAsStringAsync().Result)!.AsArray().Select(thing => thing!.DeepClone())];
    }

    private HttpResponseMessage? Relationship(Guid id)
    {
        if (!_ends.TryGetValue(id, out var ends)) return null;

        var properties = new JsonObject([.. _properties
            .Where(held => held.Key.Holder == id && !JsonNode.Parse(held.Value)!["IsInherited"]!.GetValue<bool>())
            .Select(held => KeyValuePair.Create(held.Key.Property, JsonNode.Parse(held.Value)!["Value"]?.DeepClone()))]);
        return Json(new JsonObject
        {
            ["Id"] = id.ToString(), ["SubjectId"] = ends.Subject.ToString(), ["PredicateId"] = ends.Predicate.ToString(),
            ["TargetId"] = ends.Target.ToString(), ["Properties"] = properties,
        }.ToJsonString());
    }

    private HttpResponseMessage Written(HttpRequestMessage request, string path)
    {
        var body = request.Content is { } content && content.ReadAsStringAsync().Result is { Length: > 0 } text ? JsonNode.Parse(text) : null;
        if (path == "/api/operator-activity")
        {
            Reported.Add(body!);
            return Json("{}");
        }
        var sent = new WriteSent(request.Method.Method, path, body);
        Writes.Add(sent);
        return Refusing(sent) ?? Json(path == "/api/relationships" ? $$"""{"Id":"{{IdentifierGiven}}"}""" : "{}");
    }

    public static JsonElement Parsed(ModelContextProtocol.Protocol.CallToolResult answer)
    {
        answer.IsError.Should().NotBe(true, TextOf(answer));
        return JsonDocument.Parse(TextOf(answer)).RootElement;
    }

    public static (string, object?)[] With((string, object?)[] arguments, params (string, object?)[] added) =>
        [.. arguments, ("reason", WhyItChanges), .. added];

    public static async Task<JsonElement> PreviewAsync(ServerUnderTest server, string tool, params (string, object?)[] arguments) =>
        Parsed(await AskingATool.AskAsync(server, tool, With(arguments)));

    public static async Task<ModelContextProtocol.Protocol.CallToolResult> AgreedAsync(
        ServerUnderTest server, string tool, params (string, object?)[] arguments)
    {
        var digest = (await PreviewAsync(server, tool, arguments)).GetProperty("digest").GetString();
        return await AskingATool.AskAsync(server, tool, With(arguments, ("preview", false), ("confirm_digest", digest)));
    }
}
