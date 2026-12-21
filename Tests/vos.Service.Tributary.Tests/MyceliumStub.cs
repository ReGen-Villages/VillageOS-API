using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Helpers;
using System.Text.RegularExpressions;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace vos.Service.Tributary.Tests;

// The two Mycelium calls every /handle integration test has to answer — look the endpoint Thing up
// by name, then serve its effective properties. Each router returns null when the request is for
// something else, so a test chains them with ?? and ends on its own upstream stub.
internal static class MyceliumStub
{
    internal static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    internal static HttpResponseMessage Binary(byte[] bytes, string? contentType)
    {
        var content = new ByteArrayContent(bytes);
        if (contentType != null)
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    // The predicate the ingest relates through to say which registration wrote onto a Thing. A model
    // that has ever been ingested into holds one, so every stubbed snapshot carries it.
    private static readonly Guid ObservedPredicateId = Guid.NewGuid();

    // Every stubbed registration names the kind of the entities it creates, as a registration must before a bulk fetch writes.
    private static readonly Guid IsPredicateId = Guid.NewGuid();
    private static readonly Guid EntityKindPredicateId = Guid.NewGuid();
    private static readonly Guid KindOfEveryEntity = Guid.NewGuid();

    internal static HttpResponseMessage? RouteRelationshipWrite(HttpRequestMessage request)
    {
        if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/model/fragment")
            return Json("{\"relationshipsCreated\":1}");
        return null;
    }

    internal const int EndpointArchetypeTimeoutSeconds = 10;

    // The registration a handle test names "EP", read the three ways Tributary reads it before it calls out.
    internal static HttpResponseMessage? RouteEndpoint(HttpRequestMessage request, Guid id, string properties) =>
        RouteFindThing(request, id, "EP")
        ?? RouteEffectiveProperties(request, id, properties)
        ?? RouteKindsFromProperties(request, id, properties);

    internal static HttpResponseMessage? RouteEndpointAsGiven(HttpRequestMessage request, Guid id, string properties) =>
        RouteFindThing(request, id, "EP")
        ?? RouteEffectivePropertiesAsGiven(request, id, properties)
        ?? RouteKindsFromProperties(request, id, properties);

    internal static HttpResponseMessage? RouteFindThing(HttpRequestMessage request, Guid id, string name)
    {
        if (request.Method == HttpMethod.Get
            && request.RequestUri!.AbsolutePath == "/api/things"
            && request.RequestUri.Query.Contains($"name={name}"))
            return Json($$"""{"Id":"{{id}}","Name":"{{name}}"}""");
        return null;
    }

    internal static Guid EntityNamed(string name) => RelatedThings.IdentifierOf(KindOfEveryEntity, name);

    internal static HttpResponseMessage? RouteHeldEntity(HttpRequestMessage request, string name)
    {
        var id = EntityNamed(name);
        if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == $"/api/things/{id}")
            return Json($$"""{"Id":"{{id}}","Name":"{{name}}"}""");
        return null;
    }

    // The broker's effective properties include what an endpoint inherits, such as the Endpoint archetype's timeout.
    internal static HttpResponseMessage? RouteEffectiveProperties(HttpRequestMessage request, Guid id, string jsonObject) =>
        RouteEffectivePropertiesAsGiven(request, id, WithTheEndpointArchetypesTimeout(jsonObject));

    internal static HttpResponseMessage? RouteEffectivePropertiesAsGiven(HttpRequestMessage request, Guid id, string jsonObject)
    {
        if (request.Method == HttpMethod.Get
            && request.RequestUri!.AbsolutePath == $"/api/things/{id}/properties")
            return Json(jsonObject);
        return null;
    }

    private static string WithTheEndpointArchetypesTimeout(string jsonObject)
    {
        if (JsonNode.Parse(jsonObject) is not JsonObject properties
            || !properties.Any(property => property.Key.StartsWith("Endpoint.", StringComparison.Ordinal))
            || properties.ContainsKey("Endpoint.timeout"))
            return jsonObject;
        properties["Endpoint.timeout"] = new JsonObject { ["Value"] = EndpointArchetypeTimeoutSeconds };
        return properties.ToJsonString();
    }

    // The broker's asset store, stubbed exactly as Tributary relies on it: bytes in, 201 and a
    // { hash } ticket naming the content. Captured deposits let a test read what was kept — and
    // count that a repeat served from cache kept nothing.
    internal static HttpResponseMessage? RouteAssetDeposit(
        HttpRequestMessage request, string ticket, List<(byte[] Bytes, string? ContentType)>? deposits = null)
    {
        if (request.Method != HttpMethod.Post || request.RequestUri!.AbsolutePath != "/api/assets")
            return null;
        deposits?.Add((
            request.Content!.ReadAsByteArrayAsync().GetAwaiter().GetResult(),
            request.Content.Headers.ContentType?.ToString()));
        return new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = new StringContent($$"""{"hash":"{{ticket}}"}""", Encoding.UTF8, "application/json")
        };
    }

    // The observation write a ticket rides in on, captured so a test can read what landed on the
    // subject's series.
    internal static HttpResponseMessage? RouteObservationWrite(
        HttpRequestMessage request, Guid thingId, List<string>? payloads = null)
    {
        if (request.Method != HttpMethod.Post
            || request.RequestUri!.AbsolutePath != $"/api/things/{thingId}/observations")
            return null;
        payloads?.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
        return Json("""{"accepted":1}""");
    }

    internal static HttpResponseMessage? RouteDeposit(HttpRequestMessage request, List<string>? payloads = null)
    {
        if (request.Method != HttpMethod.Post || request.RequestUri!.AbsolutePath != "/api/sediment")
            return null;
        payloads?.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
        return new HttpResponseMessage(HttpStatusCode.Accepted)
        {
            Content = new StringContent("""{"batchId":1}""", Encoding.UTF8, "application/json")
        };
    }

    internal static HttpResponseMessage ReadingsQueueFull(string? retryAfter)
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent("""{"error":"The readings queue is full; nothing in this request was queued."}""",
                Encoding.UTF8, "application/json")
        };
        if (retryAfter is not null)
            refusal.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
        return refusal;
    }

    // One kind an endpoint reaches, and the keys that kind requires of it.
    internal readonly record struct Kind(string Role, string Name, params string[] Requires);

    // The scoped snapshot Tributary reads to learn which kinds an endpoint reaches. The predicate
    // Things are included because a real snapshot only carries them when the selector names them —
    // leaving them out here would make every test agree with a resolver that reads nothing.
    // Derives the relationships from the same effective-properties document the test already writes, the way
    // a seed declares them beside its templates. A test keeps declaring its endpoint's shape in one place, and
    // the words it uses there are the ones the old string-valued keys used, so the tests read as they
    // did before while the service under test sees only relationships.
    private static readonly (string Key, string Word, string Role, string Kind)[] DerivedKinds =
    [
        ("responseKind", "binary", EndpointKindRoles.ResponseBody, "BinaryResponse"),
        ("responseKind", "json", EndpointKindRoles.ResponseBody, "JsonResponse"),
        ("authKind", "tokenexchange", EndpointKindRoles.Authentication, "TokenExchangeAuthentication"),
        ("pagingKind", "offset", EndpointKindRoles.Paging, "OffsetPaging"),
    ];

    // The identifier is the test's own, not made per read, so one test's calls spend one count.
    internal readonly record struct Budget(Guid Id, string Name, string RequestCount, string WindowSeconds, string? ArrivalMarginSeconds = "0.8");

    internal static HttpResponseMessage? RouteKindsFromProperties(
        HttpRequestMessage request, Guid endpointId, string effectiveProperties,
        IReadOnlyCollection<Guid>? alreadyObserved = null, bool historySource = false,
        IReadOnlyList<Budget>? budgets = null)
    {
        var kinds = new List<Kind>();
        foreach (var (key, word, role, kind) in DerivedKinds)
        {
            var declared = Regex.Match(effectiveProperties,
                "\"(?:[^\"]*\\.)?" + key + "\"\\s*:\\s*\\{\\s*\"Value\"\\s*:\\s*\"([^\"]*)\"",
                RegexOptions.IgnoreCase);
            if (declared.Success && string.Equals(declared.Groups[1].Value.Trim(), word, StringComparison.OrdinalIgnoreCase))
                kinds.Add(new Kind(role, kind));
        }
        return RouteKindsAndObserved(request, endpointId, alreadyObserved ?? [], historySource, budgets ?? [], [.. kinds]);
    }

    internal static HttpResponseMessage? RouteKinds(HttpRequestMessage request, Guid endpointId, params Kind[] kinds) =>
        RouteKindsAndObserved(request, endpointId, [], historySource: false, [], kinds);

    internal static HttpResponseMessage? RouteKindsAndBudgets(
        HttpRequestMessage request, Guid endpointId, IReadOnlyList<Budget> budgets, params Kind[] kinds) =>
        RouteKindsAndObserved(request, endpointId, [], historySource: false, budgets, kinds);

    // The same snapshot, with the `observed` relationships the endpoint already carries — what a real read
    // returns on every run after the first, and what stops a second one writing a parallel relationship.
    private static HttpResponseMessage? RouteKindsAndObserved(
        HttpRequestMessage request, Guid endpointId, IReadOnlyCollection<Guid> alreadyObserved, bool historySource,
        IReadOnlyList<Budget> budgets, params Kind[] kinds)
    {
        if (request.Method != HttpMethod.Post || request.RequestUri!.AbsolutePath != "/api/snapshots")
            return null;

        var bindsId = Guid.NewGuid();
        var things = new List<string>
        {
            Thing(endpointId, "endpoint"),
            Thing(ObservedPredicateId, ObservedEdges.PredicateName),
            Thing(LandIntakeRoles.Observed.Id, "Observed"),
            Thing(bindsId, RoleBindings.BindsPredicateName),
            Thing(IsPredicateId, "is"),
            Thing(EntityKindPredicateId, LandIntakeRoles.EntityKind.Word),
            Thing(LandIntakeRoles.EntityKind.Id, "EntityKind"),
            Thing(KindOfEveryEntity, "ReadingPoint"),
        };
        var edges = new List<string>
        {
            Edge(LandIntakeRoles.Observed.Id, bindsId, ObservedPredicateId),
            Edge(LandIntakeRoles.EntityKind.Id, bindsId, EntityKindPredicateId),
            Edge(endpointId, EntityKindPredicateId, KindOfEveryEntity),
        };
        if (historySource)
        {
            var historyKind = Guid.NewGuid();
            things.AddRange([Thing(historyKind, "HistoryEndpoint"), Thing(LandIntakeRoles.HistorySource.Id, "HistorySource")]);
            edges.AddRange([Edge(endpointId, IsPredicateId, historyKind), Edge(LandIntakeRoles.HistorySource.Id, bindsId, historyKind)]);
        }
        foreach (var kind in kinds)
        {
            var roleId = Guid.NewGuid();
            var kindId = Guid.NewGuid();
            things.Add(Thing(roleId, kind.Role));
            things.Add(Thing(kindId, kind.Name, kind.Requires));
            edges.Add(Edge(endpointId, roleId, kindId));
        }

        foreach (var observed in alreadyObserved)
            edges.Add(Edge(endpointId, ObservedPredicateId, observed));

        if (budgets.Count > 0)
        {
            var needs = Guid.NewGuid();
            var has = Guid.NewGuid();
            var licence = Guid.NewGuid();
            things.AddRange([
                Thing(needs, "needs"), Thing(has, "has"), Thing(licence, "Licence"),
                Thing(PlatformRoles.Licence.Id, "Licence"), Thing(PlatformRoles.Holding.Id, "Holding")]);
            edges.AddRange([
                Edge(PlatformRoles.Licence.Id, bindsId, needs), Edge(PlatformRoles.Holding.Id, bindsId, has),
                Edge(endpointId, needs, licence)]);
            foreach (var budget in budgets)
            {
                (string Name, string Json)[] stated =
                [
                    ("requestCount", budget.RequestCount), ("windowSeconds", budget.WindowSeconds),
                    .. budget.ArrivalMarginSeconds is { } margin ? [("arrivalMarginSeconds", margin)] : Array.Empty<(string, string)>(),
                ];
                things.Add(ThingStating(budget.Id, budget.Name, stated));
                edges.Add(Edge(licence, has, budget.Id));
            }
        }

        return Json("{\"watermark\":0,\"snapshot\":{"
            + "\"watermark\":0,\"things\":[" + string.Join(",", things) + "],"
            + "\"relationships\":[" + string.Join(",", edges) + "]}}");
    }

    private static string Edge(Guid subjectId, Guid predicateId, Guid targetId) =>
        "{\"id\":\"" + Guid.NewGuid() + "\",\"name\":null,\"subjectId\":\"" + subjectId
        + "\",\"predicateId\":\"" + predicateId + "\",\"targetId\":\"" + targetId
        + "\",\"properties\":{},\"inheritedProperties\":{},\"states\":[]}";

    private static string ThingStating(Guid id, string name, params (string Name, string Json)[] stated)
    {
        var values = stated.Select(value =>
            "\"" + value.Name + "\":{\"value\":" + value.Json + ",\"typeInfo\":\"vos.LongInteger\",\"mode\":null}");
        return "{\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"isArchetype\":false,"
            + "\"properties\":{" + string.Join(",", values) + "},"
            + "\"inheritedProperties\":{},\"states\":[],\"relationships\":[]}";
    }

    private static string Thing(Guid id, string name, params string[] declaredProperties)
    {
        var declared = declaredProperties.Select(property =>
            "\"" + property + "\":{\"value\":null,\"typeInfo\":null,\"mode\":null}");
        return "{\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"isArchetype\":false,"
            + "\"properties\":{" + string.Join(",", declared) + "},"
            + "\"inheritedProperties\":{},\"states\":[],\"relationships\":[]}";
    }
}
