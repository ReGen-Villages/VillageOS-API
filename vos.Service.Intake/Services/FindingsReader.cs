using System.Text.Json;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

// What the page a submitter opens is drawn from, read out of the model that page cannot read for itself.
//
// Nothing here names a dashboard, an archetype or a predicate. The page is whichever Thing the model binds
// to the page role the request names; the Things that never travel are whichever archetype it binds
// to the role of carrying personal details; and the relationships the reading follows are the ones that
// page's own specification walks. So a project may re-author the page, and what a submitter is sent follows
// it without a change here.
//
// The walk is rooted at one site and follows each relationship the way the specification follows it. A selector naming
// the archetypes instead would answer with every Thing of that kind in the model — which in a staging
// model is every other submitter's land.
//
// A snapshot is read here as the broker wrote it rather than through SnapshotDocument,
// because what the answer carries is the broker's own envelope and not a shape of this service's. The
// broker serializes with no naming policy, so the payload's own fields are lower-case and everything it
// serialized off a Thing keeps the capital it was declared with.
public static class FindingsReader
{
    // The archetype whose members never leave the model, through the role the platform's land-intake template binds
    // it with.
    public static readonly Role PersonalDetailRole = LandIntakeRoles.PersonalDetail;

    public const string SpecificationProperty = "specification";
    public const string EmailAddressProperty = "emailAddress";

    // How a lever names its input in words a reader knows: the archetype through its role, and the predicate
    // by the name the platform's site-analysis template declares; the two agree by that string and nothing else.
    public static readonly Role PropertyNameRole = LandIntakeRoles.PropertyName;
    public const string NamesPropertyOfPredicate = "namesPropertyOf";

    private static readonly Role[] FollowedFromAnInput =
    [
        LandIntakeRoles.AdjustableBy, LandIntakeRoles.HighestHeldBy, LandIntakeRoles.FallsBackTo, LandIntakeRoles.SourceStatus,
        LandIntakeRoles.RestsOn, LandIntakeRoles.MeasuredIn,
    ];
    private static readonly Role[] RecognisedBesideAnInput =
        [LandIntakeRoles.Submitter, LandIntakeRoles.Unsourced, LandIntakeRoles.NumberWithoutUnit, LandIntakeRoles.YesOrNo];

    private static readonly string[] WidgetsThatTakeEdits = ["inputs", "shareBoxes", "checkList"];

    public static Role? OfferedPage(Guid? roleId) => LandIntakeRoles.SubmitterPages.FirstOrDefault(page => page.Id == roleId);

    // What the model declares for one page, plus the contact of the one submission being asked about. Read
    // together because none of it is answered to anybody: the address is compared against the ticket and
    // dropped, and the bindings decide what the second read may carry. Only the `binds` relationships
    // travel, so the contact's own relationships stay out of a read that answers nothing to anybody.
    public static SubscriptionSelector DeclarationSelector(Guid contactId, Role page) => new()
    {
        Ids = [contactId, page.Id, PersonalDetailRole.Id, LandIntakeRoles.AwaitingDiscovery.Id],
        Names = [RoleBindings.BindsPredicateName],
        Traverse = [RoleBindings.FollowBindings],
        IncludeIsAncestors = false,
        IncludeRelationships = true,
        Relationships = [RoleBindings.CarryBindings],
    };

    public static SubmitterDeclarations ReadDeclarations(JsonElement snapshot, Guid contactId, Role page)
    {
        var things = Things(snapshot).ToList();

        var pages = Bound(snapshot, things, page);
        var personal = Bound(snapshot, things, PersonalDetailRole);
        RefuseAModelThatCannotAnswerSafely(page, pages, personal);

        var specification = PropertyText(pages[0], SpecificationProperty)
            ?? throw new ModelNotSeededError(
                $"the page the role {page.Word} binds carries no '{SpecificationProperty}', so there is "
                + "nothing to draw. Seed the model from the analysis templates.");

        var awaitingDiscovery = Bound(snapshot, things, LandIntakeRoles.AwaitingDiscovery);

        return new SubmitterDeclarations(
            specification,
            Identifier(personal[0]),
            AddressOf(things, contactId),
            awaitingDiscovery.Length == 1 ? FieldText(awaitingDiscovery[0], "Name") : null);
    }

    public static bool HoldsState(IEnumerable<JsonElement> things, Guid thingId, string? state) =>
        state is not null
        && things.Any(thing =>
            Identifier(thing) == thingId
            && MyceliumClientBase.TryGetPropertyCaseInsensitive(thing, "States", out var states)
            && states.ValueKind == JsonValueKind.Array
            && states.EnumerateArray().Any(held => held.GetString() == state));

    public static SubscriptionSelector CallRecordSelector(Guid siteId) => new()
    {
        Ids = [siteId, PlatformRoles.CallRecord.Id],
        Names = [RoleBindings.BindsPredicateName],
        Traverse = [RoleBindings.FollowBindings],
        IncludeIsAncestors = false,
        IncludeRelationships = true,
        Relationships =
        [
            RoleBindings.CarryBindings,
            new RelationshipRule { PredicateRole = PlatformRoles.CallRecord.Id, Direction = "outgoing" },
        ],
    };

    public static List<Guid> CallRecordsOf(JsonElement snapshot, Guid siteId)
    {
        var predicates = Bound(snapshot, Things(snapshot).ToList(), PlatformRoles.CallRecord).Select(Identifier).ToHashSet();
        return
        [
            .. Relationships(snapshot)
                .Where(edge => Field(edge, "SubjectId") == siteId && predicates.Contains(Field(edge, "PredicateId")))
                .Select(Identifier),
        ];
    }

    public static bool IsBlockedCallEnteredFor(JsonElement record, string state) =>
        MyceliumClientBase.TryGetPropertyCaseInsensitive(record, "Properties", out var properties)
        && properties.ValueKind == JsonValueKind.Object
        && CallProperty(properties, "__CallRecordState") == state
        && CallProperty(properties, "__CallState") == "Blocked";

    private static string? CallProperty(JsonElement properties, string name)
    {
        if (!properties.TryGetProperty(name, out var held)) return null;
        var value = held.ValueKind == JsonValueKind.Object && held.TryGetProperty("value", out var enveloped) ? enveloped : held;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    public static SubscriptionSelector ContactSelector(Guid contactId) => new()
    {
        Ids = [contactId],
        IncludeIsAncestors = false,
        IncludeRelationships = false,
    };

    public static string? ReadContactAddress(JsonElement snapshot, Guid contactId) =>
        AddressOf(Things(snapshot).ToList(), contactId);

    private static string? AddressOf(List<JsonElement> things, Guid contactId) =>
        things.FirstOrDefault(thing => Identifier(thing) == contactId) is { ValueKind: JsonValueKind.Object } named
            ? PropertyText(named, EmailAddressProperty)
            : null;

    // The reading the page is drawn from: the site, and what the specification's own walks reach from
    // it. Depth is unbounded because a walk that nests — a site to its parcel to where the boundary came
    // from — is one the specification writes as one step; the platform stops as soon as a hop reaches nothing new.
    public static SubscriptionSelector FindingsSelector(Guid siteId, string specification, bool namesHeld = false)
    {
        using var parsed = JsonDocument.Parse(specification);
        var walked = InStepOrder(WalksIn(parsed.RootElement).FromTheSite);
        var takesEdits = TakesEdits(parsed.RootElement);
        var namesInputs = takesEdits || OffersLevers(parsed.RootElement);
        var readsOnlyWhoMaySet = takesEdits && namesHeld;
        var readsNames = namesInputs && !readsOnlyWhoMaySet;
        var sourceSteps = SourceStepsIn(parsed.RootElement);
        var readsBindings = namesInputs || sourceSteps.Count > 0;
        Role[] followedFromAnInput = takesEdits && readsNames ? FollowedFromAnInput : [];
        // A predicate is a Thing, and what draws the reading reads a relationship's predicate by looking that
        // Thing up. Asked for alongside the relationships they join, or an `is` relationship is one nothing can read
        // and no Thing can be told what it is.
        return new SubscriptionSelector
        {
            Ids =
            [
                siteId, .. namesInputs ? [PropertyNameRole.Id] : Array.Empty<Guid>(), .. sourceSteps.Select(step => step.Role),
                .. takesEdits ? FollowedFromAnInput.Concat(RecognisedBesideAnInput).Select(role => role.Id) : [],
                .. ThingsNamedIn(parsed.RootElement), .. walked.Select(step => step.Walk.Predicate).Distinct(),
            ],
            Names =
            [
                PlatformPredicates.Is,
                .. namesInputs ? [NamesPropertyOfPredicate] : Array.Empty<string>(),
                .. readsBindings ? [RoleBindings.BindsPredicateName] : Array.Empty<string>(),
            ],
            // The names are followed to their archetypes last, and the role to the archetype it binds after
            // that, so none of the page's walks is applied to those archetypes.
            Traverse =
            [
                .. walked.Select(TraverseRuleFor),
                .. sourceSteps.Select(step => new TraverseRule { PredicateRole = step.Role, Direction = step.Direction, Depth = 1 }),
                .. followedFromAnInput.Select(role => new TraverseRule { PredicateRole = role.Id, Direction = "outgoing", Depth = 1 }),
                .. readsNames
                    ? [new TraverseRule { Predicate = NamesPropertyOfPredicate, Direction = "outgoing", Depth = 1 }]
                    : Array.Empty<TraverseRule>(),
                .. readsBindings ? [RoleBindings.FollowBindings] : Array.Empty<TraverseRule>(),
            ],
            BoundTypes = readsNames ? [PropertyNameRole.Id] : null,
            // Only the relationships the walks followed, and each reached Thing's own `is`. The archetypes are
            // reached through their members, and without rules every other submitter's `is` edge onto a shared
            // archetype would arrive with them, to be dropped by the reader at the cost of carrying them.
            Relationships =
            [
                .. walked.Select(step => step.Walk).Distinct().Select(RelationshipRuleFor),
                new RelationshipRule { Predicate = PlatformPredicates.Is, Direction = "outgoing" },
                .. sourceSteps.Select(step => new RelationshipRule { PredicateRole = step.Role, Direction = step.Direction }),
                .. followedFromAnInput.Select(role => new RelationshipRule { PredicateRole = role.Id, Direction = "outgoing" }),
                .. readsNames
                    ? [new RelationshipRule { Predicate = NamesPropertyOfPredicate, Direction = "outgoing" }]
                    : Array.Empty<RelationshipRule>(),
                .. readsOnlyWhoMaySet
                    ? [new RelationshipRule { PredicateRole = LandIntakeRoles.AdjustableBy.Id, Direction = "incoming" }]
                    : Array.Empty<RelationshipRule>(),
                .. readsBindings
                    ? [RoleBindings.CarryBindings]
                    : Array.Empty<RelationshipRule>(),
            ],
        };
    }

    public static List<Guid> KindsListedWithNoWalk(string specification)
    {
        using var parsed = JsonDocument.Parse(specification);
        return [.. WalksIn(parsed.RootElement).KindsListedWithNoWalk];
    }

    public static SubscriptionSelector KindsSelector(IReadOnlyCollection<Guid> kinds) => new()
    {
        Ids = [PlatformRoles.SharedBetweenGroups.Id, .. kinds],
        Names = [PlatformPredicates.Is, RoleBindings.BindsPredicateName],
        Traverse = [RoleBindings.FollowBindings],
        IncludeIsAncestors = true,
        Relationships =
        [
            new RelationshipRule { Predicate = PlatformPredicates.Is, Direction = "outgoing" },
            RoleBindings.CarryBindings,
        ],
    };

    // Each member of a kind not shared between groups belongs to some submitter, so a page listing it with no walk
    // from the site would send every one of them.
    public static void RefuseKindsNotShared(JsonElement snapshot, IReadOnlyCollection<Guid> kinds)
    {
        var things = Things(snapshot).ToList();
        var sharedBetweenGroups = Bound(snapshot, things, PlatformRoles.SharedBetweenGroups) is [var only]
            ? Identifier(only)
            : (Guid?)null;
        var isPredicate = things
            .Where(thing => FieldText(thing, "Name") == PlatformPredicates.Is)
            .Select(Identifier)
            .ToHashSet();
        var kindsAbove = Relationships(snapshot)
            .Where(edge => isPredicate.Contains(Field(edge, "PredicateId")))
            .ToLookup(edge => Field(edge, "SubjectId"), edge => Field(edge, "TargetId"));

        var heldKinds = things.Where(thing => kinds.Contains(Identifier(thing))).ToDictionary(Identifier);
        var notShared = kinds
            .Where(kind => sharedBetweenGroups is not { } shared || !heldKinds.ContainsKey(kind) || !IsAbove(shared, kind, kindsAbove))
            .Select(kind => heldKinds.TryGetValue(kind, out var held) ? FieldText(held, "Name") ?? kind.ToString() : kind.ToString())
            .ToArray();

        if (notShared.Length > 0)
            throw new ModelNotSeededError(
                $"the page lists {string.Join(", ", notShared)} with no walk from the site, and only a kind shared "
                + "between groups may be listed that way. Seed the model from the analysis templates.");
    }

    private static bool IsAbove(Guid above, Guid kind, ILookup<Guid, Guid> kindsAbove)
    {
        var seen = new HashSet<Guid>();
        var waiting = new Queue<Guid>(kindsAbove[kind]);
        while (waiting.TryDequeue(out var next))
        {
            if (next == above) return true;
            if (seen.Add(next))
                foreach (var further in kindsAbove[next]) waiting.Enqueue(further);
        }
        return false;
    }

    public static SubscriptionSelector MembersSelector(string specification)
    {
        using var parsed = JsonDocument.Parse(specification);
        var page = WalksIn(parsed.RootElement);
        var walked = InStepOrder(page.FromListedMembers);
        return new SubscriptionSelector
        {
            Ids = [.. walked.Select(step => step.Walk.Predicate).Distinct()],
            TypeIds = [.. page.KindsListedWithNoWalk],
            Names = [PlatformPredicates.Is],
            Traverse = [.. walked.Select(TraverseRuleFor)],
            Relationships =
            [
                .. walked.Select(step => step.Walk).Distinct().Select(RelationshipRuleFor),
                new RelationshipRule { Predicate = PlatformPredicates.Is, Direction = "outgoing" },
            ],
        };
    }

    public static JsonDocument Joined(JsonElement findings, JsonElement members)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var section in (string[])["things", "relationships"])
            {
                writer.WriteStartArray(section);
                var written = new HashSet<Guid>();
                foreach (var entity in Section(findings, section).Concat(Section(members, section)))
                    if (written.Add(Identifier(entity))) entity.WriteTo(writer);
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }
        return JsonDocument.Parse(buffer.ToArray());
    }

    private sealed record SourceStep(Guid Role, string Direction);

    // A coverage relates to the site it covers, so the first step is followed inbound from the site.
    private static List<SourceStep> SourceStepsIn(JsonElement specification) =>
        specification.TryGetProperty("sources", out var sources) && sources.ValueKind == JsonValueKind.Object
            ?
            [
                new SourceStep(sources.GetProperty("coverage").GetGuid(), "incoming"),
                new SourceStep(sources.GetProperty("source").GetGuid(), "outgoing"),
                new SourceStep(sources.GetProperty("variable").GetGuid(), "outgoing"),
                new SourceStep(sources.GetProperty("licence").GetGuid(), "outgoing"),
            ]
            : [];

    internal static bool OffersLevers(JsonElement specification) =>
        PropertiesIn(specification).Any(property => property.Name == "levers");

    public static bool TakesEdits(string specification)
    {
        using var parsed = JsonDocument.Parse(specification);
        return TakesEdits(parsed.RootElement);
    }

    private static bool TakesEdits(JsonElement specification) =>
        PropertiesIn(specification).Any(property => property.Name switch
        {
            "editable" => property.Value.ValueKind == JsonValueKind.True,
            "type" => property.Value.ValueKind == JsonValueKind.String && WidgetsThatTakeEdits.Contains(property.Value.GetString()),
            _ => false,
        });

    private static IEnumerable<JsonProperty> PropertiesIn(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => PropertiesIn(property.Value).Prepend(property)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(PropertiesIn),
        _ => [],
    };

    // Everything the reading reached except what carries personal details, which is dropped
    // whatever walk arrived at it rather than by trusting that no walk does.
    public static List<JsonElement> ThingsToAnswerWith(JsonElement snapshot, Guid personalDetailArchetype)
    {
        var things = Things(snapshot).ToList();
        var withheld = ArchetypeAndItsMembers(personalDetailArchetype, things, snapshot);
        return [.. things.Where(thing => !withheld.Contains(Identifier(thing)))];
    }

    // The relationships between the Things being answered with. A relationship to one that was withheld is
    // withheld with it: it would name an identifier the answer does not carry, and say that the site
    // relates to something the reader is not shown.
    public static List<JsonElement> RelationshipsToAnswerWith(JsonElement snapshot, IEnumerable<JsonElement> things)
    {
        var answered = things.Select(Identifier).ToHashSet();
        return
        [
            .. Relationships(snapshot).Where(edge =>
                answered.Contains(Field(edge, "SubjectId")) && answered.Contains(Field(edge, "TargetId"))),
        ];
    }

    // The page holds the names these relationships start at, so they are answered though this reading holds no such Thing.
    public static List<JsonElement> WhoMaySetInputsNotAnswered(JsonElement snapshot, List<JsonElement> things)
    {
        var answered = things.Select(Identifier).ToHashSet();
        var adjustableBy = Bound(snapshot, things, LandIntakeRoles.AdjustableBy).Select(Identifier).ToHashSet();
        return
        [
            .. Relationships(snapshot).Where(edge =>
                adjustableBy.Contains(Field(edge, "PredicateId"))
                && !answered.Contains(Field(edge, "SubjectId")) && answered.Contains(Field(edge, "TargetId"))),
        ];
    }

    // Whose ranges the answer has to carry: every Thing holding a state. A verdict row is drawn
    // only for a Thing in one of the states its specification names, and the target it reads comes off the range
    // that judged it — so this is exactly the set the page will ask about, and no more.
    public static List<Guid> JudgedThings(IEnumerable<JsonElement> things) =>
    [
        .. things
            .Where(thing => MyceliumClientBase.TryGetPropertyCaseInsensitive(thing, "States", out var states)
                            && states.ValueKind == JsonValueKind.Array
                            && states.GetArrayLength() > 0)
            .Select(Identifier),
    ];

    // Both bindings or neither. A model binding the page but not the archetype carrying personal details
    // would answer a submitter with a reading nothing was filtered out of, and that filter is the only
    // thing standing between a walk and a landowner's address. A role bound to two Things is the same
    // refusal: which of them was meant is not this service's to guess.
    private static void RefuseAModelThatCannotAnswerSafely(Role page, JsonElement[] pages, JsonElement[] personal)
    {
        var wrong = new[]
        {
            pages.Length == 1 ? null : $"{pages.Length} Things bound to the role {page.Word}",
            personal.Length == 1 ? null : $"{personal.Length} Things bound to the role {PersonalDetailRole.Word}",
        }.OfType<string>().ToArray();

        if (wrong.Length > 0)
            throw new ModelNotSeededError(
                $"this model holds {string.Join(" and ", wrong)}, and answering a submitter needs exactly "
                + "one of each: a page to draw, and the archetype whose members never travel with it. "
                + "Seed the model from the analysis templates.");
    }

    // One relationship a specification follows. Both shapes a specification writes a walk in — a step in
    // a binding's via, and the predicate a scope narrows through — are the same question of the model.
    private readonly record struct Walk(Guid Predicate, bool Inbound);

    // A chart's class bounds are read off class Things that no walk from the site reaches.
    private static List<Guid> ThingsNamedIn(JsonElement specification)
    {
        var found = new HashSet<Guid>();
        CollectNamedThings(specification, found);
        return [.. found.Order()];
    }

    private static void CollectNamedThings(JsonElement element, HashSet<Guid> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (FieldIdentifier(element, "thing") is { } named) found.Add(named);
                foreach (var property in element.EnumerateObject()) CollectNamedThings(property.Value, found);
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray()) CollectNamedThings(item, found);
                break;
        }
    }

    private readonly record struct Step(int FromRoot, Walk Walk);

    private sealed class PageWalks
    {
        public HashSet<Step> FromTheSite { get; } = [];
        public HashSet<Step> FromListedMembers { get; } = [];
        public SortedSet<Guid> KindsListedWithNoWalk { get; } = [];
    }

    // The platform follows each rule from everything the rules before it reached, so a walk comes after the walks
    // leading to it. Identifier order within one step keeps one page's question to the platform the same on every read.
    private static List<Step> InStepOrder(IEnumerable<Step> steps) =>
    [
        .. steps.OrderBy(step => step.FromRoot)
            .ThenBy(step => step.Walk.Predicate)
            .ThenBy(step => step.Walk.Inbound),
    ];

    private static TraverseRule TraverseRuleFor(Step step) => new()
    {
        Predicate = step.Walk.Predicate.ToString(),
        Direction = step.Walk.Inbound ? "incoming" : "outgoing",
        Depth = int.MaxValue,
    };

    private static RelationshipRule RelationshipRuleFor(Walk walk) => new()
    {
        Predicate = walk.Predicate.ToString(),
        Direction = walk.Inbound ? "incoming" : "outgoing",
    };

    private static PageWalks WalksIn(JsonElement specification)
    {
        var page = new PageWalks();
        Collect(specification, 0, page.FromTheSite, page);
        return page;
    }

    private static readonly string[] PredicateFields = ["predicate", "viaPredicate"];

    private const string ThingListKind = "thingList";

    // A binding with a via is rooted where its last step ends for what it holds, a thing list's rows are one step
    // in when it is scoped, and a thing list with neither lists members of its kind, rooted at each member.
    private static void Collect(JsonElement element, int depth, HashSet<Step> found, PageWalks page)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var isList = FieldText(element, "kind") == ThingListKind;
                var (heldDepth, heldFound, consumed) = (depth, found, (string?)null);
                if (element.TryGetProperty("via", out var via) && via.ValueKind == JsonValueKind.Array)
                {
                    var steps = via.EnumerateArray().ToArray();
                    for (var index = 0; index < steps.Length; index++)
                        foreach (var walk in WalksNamedBy(steps[index])) found.Add(new Step(depth + index + 1, walk));
                    (heldDepth, consumed) = (depth + steps.Length, "via");
                }
                else if (isList && element.TryGetProperty("scope", out var scope) && scope.ValueKind == JsonValueKind.Object)
                {
                    foreach (var walk in WalksNamedBy(scope)) found.Add(new Step(depth + 1, walk));
                    (heldDepth, consumed) = (depth + 1, "scope");
                }
                else if (isList && FieldText(element, "archetype") is { Length: > 0 })
                {
                    if (FieldIdentifier(element, "archetype") is { } kind) page.KindsListedWithNoWalk.Add(kind);
                    (heldDepth, heldFound) = (0, page.FromListedMembers);
                }

                foreach (var walk in WalksNamedBy(element)) heldFound.Add(new Step(heldDepth + 1, walk));
                foreach (var property in element.EnumerateObject())
                    if (property.Name != consumed)
                        Collect(property.Value, heldDepth, heldFound, page);
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray()) Collect(item, depth, found, page);
                break;
        }
    }

    private static IEnumerable<Walk> WalksNamedBy(JsonElement element) =>
        PredicateFields
            .Select(field => element.ValueKind == JsonValueKind.Object && FieldIdentifier(element, field) is { } predicate
                ? new Walk(predicate, Inbound: FieldText(element, "direction") == "in")
                : (Walk?)null)
            .OfType<Walk>();

    private static HashSet<Guid> ArchetypeAndItsMembers(Guid archetype, List<JsonElement> things, JsonElement snapshot)
    {
        var isPredicate = things
            .Where(thing => FieldText(thing, "Name") == PlatformPredicates.Is)
            .Select(Identifier)
            .ToHashSet();

        var withheld = Relationships(snapshot)
            .Where(edge => isPredicate.Contains(Field(edge, "PredicateId")) && Field(edge, "TargetId") == archetype)
            .Select(edge => Field(edge, "SubjectId"))
            .ToHashSet();
        withheld.Add(archetype);
        return withheld;
    }

    // The Things the role binds, read off the role Thing's own `binds` relationships in the broker's envelope.
    internal static JsonElement[] Bound(JsonElement snapshot, List<JsonElement> things, Role role)
    {
        var binds = things
            .Where(thing => FieldText(thing, "Name") == RoleBindings.BindsPredicateName)
            .Select(Identifier)
            .ToHashSet();
        var boundIds = Relationships(snapshot)
            .Where(edge => Field(edge, "SubjectId") == role.Id && binds.Contains(Field(edge, "PredicateId")))
            .Select(edge => Field(edge, "TargetId"))
            .ToHashSet();
        return [.. things.Where(thing => boundIds.Contains(Identifier(thing)))];
    }

    internal static IEnumerable<JsonElement> Things(JsonElement snapshot) => Section(snapshot, "things");

    internal static IEnumerable<JsonElement> Relationships(JsonElement snapshot) => Section(snapshot, "relationships");

    private static IEnumerable<JsonElement> Section(JsonElement snapshot, string name) =>
        MyceliumClientBase.TryGetPropertyCaseInsensitive(snapshot, name, out var section)
        && section.ValueKind == JsonValueKind.Array
            ? section.EnumerateArray()
            : [];

    public static Guid Identifier(JsonElement entity) => Field(entity, "Id");

    internal static Guid Field(JsonElement entity, string name) =>
        MyceliumClientBase.TryGetPropertyCaseInsensitive(entity, name, out var value)
        && value.TryGetGuid(out var identifier)
            ? identifier
            : Guid.Empty;

    internal static string? FieldText(JsonElement entity, string name) =>
        MyceliumClientBase.TryGetPropertyCaseInsensitive(entity, name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static Guid? FieldIdentifier(JsonElement entity, string name) =>
        Guid.TryParse(FieldText(entity, name), out var identifier) ? identifier : null;

    // What the Thing itself states for a name: its own properties first, then the override
    // sets. A value written for a name the Thing's archetype declares is never an own property — the
    // model clones the declaration under that archetype's id and writes the value inside it — so a
    // reader of the own map alone finds every submitted value absent. The same rule the
    // shared snapshot reader states; this reader works on the broker's raw envelope rather than on a
    // typed snapshot, so it spells the rule out rather than calling it.
    private static JsonElement? Property(JsonElement thing, string name)
    {
        if (MyceliumClientBase.TryGetPropertyCaseInsensitive(thing, "Properties", out var properties)
            && MyceliumClientBase.TryGetPropertyCaseInsensitive(properties, name, out var own))
            return own;

        if (!MyceliumClientBase.TryGetPropertyCaseInsensitive(thing, "InheritedOverrides", out var overrides)
            || overrides.ValueKind != JsonValueKind.Object)
            return null;

        foreach (var declaring in overrides.EnumerateObject())
        {
            if (declaring.Value.ValueKind == JsonValueKind.Object
                && MyceliumClientBase.TryGetPropertyCaseInsensitive(declaring.Value, "Properties", out var overridden)
                && MyceliumClientBase.TryGetPropertyCaseInsensitive(overridden, name, out var stated))
                return stated;
        }
        return null;
    }

    // A property's value as text. Everything read this way the model wrote as a string.
    internal static string? PropertyText(JsonElement thing, string name) =>
        Property(thing, name) is { } property
        && MyceliumClientBase.TryGetPropertyCaseInsensitive(property, "value", out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
