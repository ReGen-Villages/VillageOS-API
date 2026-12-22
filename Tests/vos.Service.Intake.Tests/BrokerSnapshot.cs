using System.Text.Json;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Tests;

// A snapshot as the broker writes one, rather than as a typed record round-trips one.
//
// The findings a submitter is answered with are the broker's own envelope passed through, so what a test
// feeds in has to be that envelope: the payload's own fields lower-case, a Thing's fields keeping the
// capital they were declared with, and a property carrying typeInfo, value and the
// writeKind that says whether a figure was stated or measured. A fixture built out of
// vos.Service.Shared.Subscriptions.SnapshotDocument carries neither the capitals nor the
// write kind, so a test written on one would pass over a service that answers a page it cannot draw.
public sealed class BrokerSnapshot
{
    private static readonly JsonSerializerOptions AsTheBrokerWritesIt = new() { PropertyNamingPolicy = null };

    private readonly List<Node> _things = [];
    private readonly List<Edge> _edges = [];

    private sealed record Node(
        Guid Id, string Name, bool IsArchetype, Dictionary<string, object> Properties,
        Dictionary<string, object>? InheritedOverrides, string[] States, Dictionary<string, object> DerivedProperties);

    private sealed record Edge(
        Guid Id, Guid SubjectId, Guid PredicateId, Guid TargetId, Dictionary<string, object>? Properties = null);

    public BrokerSnapshot Thing(
        Guid id,
        string name,
        bool isArchetype = false,
        Dictionary<string, object>? properties = null,
        string[]? states = null,
        Dictionary<string, object>? overriding = null,
        Dictionary<string, object>? derivedProperties = null)
    {
        _things.Add(new Node(
            id, name, isArchetype, properties ?? [], OverridesUnder(overriding), states ?? [], derivedProperties ?? []));
        return this;
    }

    // Values written for names an archetype declares, in the store the model actually puts
    // them in: the declaration is cloned under the archetype's id and the value written inside it, so a
    // submitted value is never an own property, so a reader looking only at the own map finds nothing.
    // A Thing overriding nothing has no store at all, null as the broker writes it, not an empty one.
    private static Dictionary<string, object>? OverridesUnder(Dictionary<string, object>? overriding) =>
        overriding is null or { Count: 0 }
            ? null
            : new Dictionary<string, object>
            {
                [ContactArchetype.ToString()] = new
                {
                    SourceId = ContactArchetype,
                    SourceName = "Contact",
                    Properties = overriding,
                },
            };

    public BrokerSnapshot Relate(Guid subject, Guid predicate, Guid target)
    {
        _edges.Add(new Edge(Guid.NewGuid(), subject, predicate, target));
        return this;
    }

    // The platform writes a call's state onto the relationship alone, so only a read of the relationship carries it.
    public BrokerSnapshot CallRecord(Guid id, Guid subject, Guid predicate, Guid connection, string enteredState, string callState)
    {
        _edges.Add(new Edge(id, subject, predicate, connection, new()
        {
            ["__CallRecordState"] = new { value = enteredState },
            ["__CallState"] = new { value = callState },
        }));
        return this;
    }

    public string? RelationshipRead(Guid id) =>
        _edges.FirstOrDefault(edge => edge.Id == id) is { } edge
            ? JsonSerializer.Serialize(
                new
                {
                    edge.Id,
                    edge.SubjectId,
                    edge.PredicateId,
                    edge.TargetId,
                    Properties = edge.Properties ?? [],
                },
                AsTheBrokerWritesIt)
            : null;

    // The role Thing, under the identifier every model declares it by, binding a Thing along `binds`.
    public BrokerSnapshot Bound(Role role, Guid bound)
    {
        if (_things.All(thing => thing.Id != BindsPredicate)) Thing(BindsPredicate, RoleBindings.BindsPredicateName);
        if (_things.All(thing => thing.Id != role.Id)) Thing(role.Id, role.Word);
        return Relate(role.Id, BindsPredicate, bound);
    }

    // The model as a deployment that was never seeded for this holds it: the page and the
    // archetype are there, and nothing says which is which.
    public BrokerSnapshot Unbound(Role role)
    {
        _edges.RemoveAll(edge => edge.SubjectId == role.Id);
        return this;
    }

    public BrokerSnapshot InState(Guid id, string state)
    {
        var at = _things.FindIndex(thing => thing.Id == id);
        _things[at] = _things[at] with { States = [.. _things[at].States, state] };
        return this;
    }

    // A Thing the model no longer holds — a submission cleared once its retention period ran.
    public BrokerSnapshot HoldingOwn(Guid id, string property, object value)
    {
        _things.Single(thing => thing.Id == id).Properties[property] = value;
        return this;
    }

    public BrokerSnapshot Without(Guid id)
    {
        _things.RemoveAll(thing => thing.Id == id);
        _edges.RemoveAll(edge => edge.SubjectId == id || edge.TargetId == id);
        return this;
    }

    // A value the model holds, in the envelope the broker writes one in.
    public static Dictionary<string, object> Stating(params (string Name, object Value, string? WriteKind)[] values) =>
        values.ToDictionary(
            stated => stated.Name,
            stated => stated.WriteKind is { } kind
                ? (object)new { typeInfo = "vos.Double", value = stated.Value, writeKind = kind }
                : new { typeInfo = "vos.Double", value = stated.Value });

    // What POST /api/snapshots answers a selector that takes the model whole.
    public string Opened() => Written(_things, _edges);

    // What it answers a selector rooted at one site: that site, what the page's own walks reach
    // from it, and what each of those is. This is the platform's job, reproduced here because the
    // whole guarantee a submitter is given rests on the walk starting at one Thing.
    public string OpenedReaching(Guid site)
    {
        var reached = new HashSet<Guid> { site };
        bool grew;
        do
        {
            grew = false;
            foreach (var edge in _edges)
            {
                var outward = edge.PredicateId == HasPredicate || edge.PredicateId == ObtainedByPredicate;
                var inward = edge.PredicateId == StudiesPredicate;
                if (outward && reached.Contains(edge.SubjectId)) grew |= reached.Add(edge.TargetId);
                if (inward && reached.Contains(edge.TargetId)) grew |= reached.Add(edge.SubjectId);
            }
        }
        while (grew);

        // What each reached Thing `is`, and the predicates the selector named, which the platform includes
        // because a page reads a relationship's predicate by looking that Thing up.
        foreach (var edge in _edges.Where(edge => edge.PredicateId == IsPredicate && reached.Contains(edge.SubjectId)).ToArray())
            reached.Add(edge.TargetId);
        foreach (var predicate in (Guid[])[IsPredicate, HasPredicate, StudiesPredicate, ObtainedByPredicate])
            reached.Add(predicate);

        var things = _things.Where(thing => reached.Contains(thing.Id)).ToList();
        return Written(
            things,
            _edges.Where(edge => reached.Contains(edge.SubjectId) && reached.Contains(edge.TargetId)).ToList());
    }

    // Where the platform would root a walk: the first id, when the selector traverses any predicate of the
    // page's own. A read that only follows role bindings takes the model whole, as the declaration reads do.
    public static Guid? RootedAt(JsonElement selector)
    {
        if (!selector.TryGetProperty("traverse", out var traverse) || traverse.ValueKind != JsonValueKind.Array)
            return null;
        var walks = traverse.EnumerateArray().Any(rule =>
            rule.TryGetProperty("predicate", out var predicate)
            && predicate.GetString() is { } name
            && name != RoleBindings.BindsPredicateName);
        return walks ? Guid.Parse(selector.GetProperty("ids")[0].GetString()!) : null;
    }

    public JsonDocument Parsed() =>
        JsonDocument.Parse(JsonSerializer.Serialize(Snapshot(_things, _edges), AsTheBrokerWritesIt));

    private static string Written(List<Node> things, List<Edge> edges) => JsonSerializer.Serialize(
        new { subscriptionId = Guid.NewGuid(), watermark = 0, snapshot = Snapshot(things, edges) },
        AsTheBrokerWritesIt);

    private static object Snapshot(List<Node> things, List<Edge> edges) => new
    {
        watermark = 0,
        things = things.Select(thing => new
        {
            thing.Id,
            thing.Name,
            thing.IsArchetype,
            thing.Properties,
            thing.InheritedOverrides,
            thing.States,
            thing.DerivedProperties,
        }),
        relationships = edges.Select(edge => new
        {
            edge.Id,
            Name = (string?)null,
            edge.SubjectId,
            edge.PredicateId,
            edge.TargetId,
            Properties = new Dictionary<string, object>(),
            States = Array.Empty<string>(),
        }),
    };

    public const string OtherSubmissionId = "1d2c3b4a-5e6f-4708-9a1b-2c3d4e5f6071";

    public static readonly Guid IsPredicate = new("33333333-3333-3333-3333-333333333333");
    public static readonly Guid BindsPredicate = new("b1bd5000-0000-5000-8000-000000000001");
    public static readonly Guid HasPredicate = new("22222222-2222-2222-2222-222222222222");
    public static readonly Guid StudiesPredicate = new("11111111-1111-1111-1111-111111111111");
    public static readonly Guid ObtainedByPredicate = new("dddddddd-dddd-dddd-dddd-dddddddddddd");

    public static readonly Guid SiteArchetype = new("44444444-4444-4444-4444-444444444444");
    public static readonly Guid StudyArchetype = new("55555555-5555-5555-5555-555555555555");
    public static readonly Guid ParcelArchetype = new("66666666-6666-6666-6666-666666666666");
    public static readonly Guid ContactArchetype = new("88888888-8888-8888-8888-888888888888");
    public static readonly Guid DashboardArchetype = new("a15028e3-4e81-5543-8795-fa511b7487aa");
    public static readonly Guid ProPage = new("b7fa446c-294f-55d5-b9c1-e32743ccdf15");
    public static readonly Guid LitePage = new("c4a1e8d2-6b3f-5a70-9e21-7d5c0b8f4a19");

    public static Guid SiteOf(string submissionId) => StableIdentity.Derive(submissionId, "site");

    public static Guid StudyOf(string submissionId) => StableIdentity.Derive(submissionId, "study");

    public static Guid ParcelOf(string submissionId) => StableIdentity.Derive(submissionId, "parcel");

    public static Guid ContactOf(string submissionId) => StableIdentity.Derive(submissionId, "contact");

    public static string AddressOn(string siteName) =>
        $"{siteName.Replace(" ", string.Empty).ToLowerInvariant()}@example.test";

    // The specification the page carries: one figure read off the site, one read through the parcel, one
    // verdict reached by walking `studies` backwards, and a provenance line walking the parcel's
    // `obtainedBy`. Between them they exercise every shape a walk is written in.
    public static readonly string PageSpecification = $$$"""
        {"title": "Site submission",
         "compare": {"label": "site", "archetype": "{{{SiteArchetype}}}"},
         "sections": [
           {"title": "The land", "widgets": [
             {"type": "kpi", "title": "Stated area",
              "value": {"kind": "property", "thing": "$scope", "property": "{{{{SiteArchetype}}}}.statedAreaHectares"},
              "origin": {"kind": "origin", "property": "{{{{ParcelArchetype}}}}.statedAreaHectares",
                         "reads": {"stated": "as submitted", "unknown": "no origin recorded"},
                         "via": [{"predicate": "{{{HasPredicate}}}", "archetype": "{{{ParcelArchetype}}}"}],
                         "source": {"via": [{"predicate": "{{{ObtainedByPredicate}}}"}]}}
             },
             {"type": "verdict", "title": "What the analysis says",
              "value": {"kind": "verdict", "via": [{"predicate": "{{{StudiesPredicate}}}", "direction": "in"}],
                        "states": [{"state": "EnergyNetPositive", "reads": "the site makes what it uses"}]}}]}]}
        """;

    // A second page over the same land, so a test can tell which of two bound pages was served.
    public const string LitePageSpecification = """
        {"title": "Weather report",
         "sections": [
           {"title": "The land", "widgets": [
             {"type": "kpi", "title": "Stated area",
              "value": {"kind": "property", "thing": "$scope", "property": "statedAreaHectares"}}]}]}
        """;

    // The model a submitter's page is drawn from: the roles with what each binds, the archetypes, one
    // submitter's site with its parcel, study and contact — and a second submitter's, which is what a test
    // about who may read what needs there to be.
    public static BrokerSnapshot WithTwoSubmissions(string submissionId = WillowBend.SubmissionId)
    {
        var snapshot = new BrokerSnapshot()
            .Thing(IsPredicate, PlatformPredicates.Is)
            .Thing(HasPredicate, SubmissionFragmentComposer.HasPredicateName)
            .Thing(StudiesPredicate, "studies")
            .Thing(ObtainedByPredicate, "obtainedBy")
            .Thing(SiteArchetype, "Site", isArchetype: true)
            .Thing(StudyArchetype, "SiteStudy", isArchetype: true)
            .Thing(ParcelArchetype, "Parcel", isArchetype: true)
            .Thing(ContactArchetype, "Contact", isArchetype: true)
            .Thing(DashboardArchetype, "Dashboard", isArchetype: true)
            .Thing(ProPage, "ProDataPage", properties: new Dictionary<string, object>
            {
                [FindingsReader.SpecificationProperty] = new { typeInfo = "vos.String", value = PageSpecification },
            })
            .Relate(ProPage, IsPredicate, DashboardArchetype)
            .Thing(LitePage, "Lite Data page", properties: new Dictionary<string, object>
            {
                [FindingsReader.SpecificationProperty] = new { typeInfo = "vos.String", value = LitePageSpecification },
            })
            .Relate(LitePage, IsPredicate, DashboardArchetype)
            .Bound(LandIntakeRoles.SubmitterProDataPage, ProPage)
            .Bound(LandIntakeRoles.SubmitterLiteDataPage, LitePage)
            .Bound(FindingsReader.PersonalDetailRole, ContactArchetype);

        return snapshot.WithSubmission(submissionId, "Willow Bend").WithSubmission(OtherSubmissionId, "Alder Rise");
    }

    private BrokerSnapshot WithSubmission(string submissionId, string siteName)
    {
        var site = SiteOf(submissionId);
        var study = StudyOf(submissionId);
        var parcel = ParcelOf(submissionId);
        var contact = ContactOf(submissionId);

        return Thing(site, siteName, properties: Stating(("statedAreaHectares", 24.0, "FactOnly")))
            .Thing(study, $"{siteName} Site Study", states: ["EnergyNetPositive"])
            .Thing(parcel, $"{siteName} Parcel-01", properties: Stating(("measuredAreaHectares", 23.6, null)))
            // The address goes where a submitted one goes: `Contact` declares `emailAddress`, so the
            // written value lands in the override store rather than among the Thing's own properties.
            .Thing(contact, $"{siteName} Contact", overriding: new Dictionary<string, object>
            {
                [FindingsReader.EmailAddressProperty] = new
                {
                    typeInfo = "vos.String",
                    value = AddressOn(siteName),
                },
            })
            .Relate(site, IsPredicate, SiteArchetype)
            .Relate(study, IsPredicate, StudyArchetype)
            .Relate(parcel, IsPredicate, ParcelArchetype)
            .Relate(contact, IsPredicate, ContactArchetype)
            .Relate(site, HasPredicate, parcel)
            .Relate(study, StudiesPredicate, site);
    }
}
