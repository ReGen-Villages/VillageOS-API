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

    public List<WriteSent> Writes { get; } = [];
    public List<JsonNode> Reported { get; } = [];
    public Func<WriteSent, HttpResponseMessage?> Refusing { get; set; } = _ => null;
    public string Declarations { get; set; } = """{"ReaderCategoriesSearched":[],"Properties":[],"Predicates":[],"Archetypes":[]}""";

    public AModelTakingChanges()
    {
        var binds = _held.Thing("binds");
        SpringKind = Kind("Spring");
        var reservoirKind = Kind("Reservoir");
        var contactKind = Kind("Contact");
        var connectionKind = Kind("Connection");
        var serviceKind = Kind("Service");
        Contains = _held.Thing("contains");
        Feeds = _held.Thing("feeds");
        Reads = _held.Thing("reads");
        CallRecord = _held.Thing("hasCall");
        StateRecord = _held.Thing("isInState");
        var notifies = _held.Thing("notifies");
        var runsOn = _held.Thing("runsOn");
        Relate(_held.Thing("personalDetail", PersonalDetails.Role), binds, contactKind);
        Relate(_held.Thing("connection", ServiceCalls.ConnectionRole), binds, connectionKind);
        Relate(_held.Thing("service", ServiceCalls.ServiceRole), binds, serviceKind);
        Relate(_held.Thing("callRecord", ServiceCalls.CallRecordRole), binds, CallRecord);
        Relate(_held.Thing("stateRecord", new Guid("100fdd31-d006-5024-b3d2-9a59dd8d2d64")), binds, StateRecord);
        Relate(_held.Thing("notifiedConnection", ServiceCalls.NotifiedConnectionRole), binds, notifies);

        var gaugeConnection = _held.Thing("Gauge connection");
        var gaugeService = _held.Thing("Gauge service");
        Relate(gaugeConnection, _held.Is, connectionKind);
        Relate(gaugeService, _held.Is, serviceKind);
        Relate(gaugeConnection, runsOn, gaugeService);
        Relate(Reads, notifies, gaugeConnection);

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

    public void Hold(Guid holder, string property, string value, string type, bool inherited = false) =>
        _properties[(holder, property)] =
            $$"""{"Path":"{{property}}","Value":{{value}},"Type":"{{type}}","IsInherited":{{(inherited ? "true" : "false")}},"InheritedFrom":null}""";

    public Task<ServerUnderTest> ServerAsync(string role = "editor") =>
        StartAsync(MyceliumFor(() => role, request => Answer(request) ?? new HttpResponseMessage(HttpStatusCode.NotFound)));

    private HttpResponseMessage? Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (request.Method != HttpMethod.Get && path != "/api/snapshots") return Written(request, path);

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
        return Refusing(sent) ?? Json("{}");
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
