using System.Text.Json;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

public sealed record AdjustableProperty(
    Guid Id, string Name, IReadOnlySet<Guid> Kinds, double? Lowest, double? Highest, double? StepSize, string? HighestHeldIn, string? FallsBackTo,
    IReadOnlyDictionary<string, string>? Wording);

public sealed record AdjustableChoice(
    Guid Predicate, string Name, IReadOnlyList<ChoiceRule> Rules, IReadOnlyDictionary<string, string>? Wording);

public sealed record ChoiceRule(IReadOnlySet<Guid> RequiredBy, IReadOnlySet<Guid> Reaching);

public sealed record AdjustableInputs(
    IReadOnlyDictionary<Guid, AdjustableProperty> Properties,
    IReadOnlyDictionary<Guid, AdjustableChoice> Choices,
    SnapshotThing ResolvedAs,
    SnapshotThing FormerlyResolvedAs,
    SnapshotThing LastChangedBy,
    SnapshotThing ReviewingSide);

// One submission's study as one read found it.
public sealed class HeldStudy(
    Guid submissionId, string? contactAddress, IReadOnlyDictionary<Guid, SnapshotThing> things, IReadOnlySet<Guid> owned,
    ILookup<Guid, Guid> kindsAbove, IReadOnlyList<SnapshotRelationship> relationships)
{
    public Guid SubmissionId => submissionId;

    public string? ContactAddress => contactAddress;

    public SnapshotThing? Owned(Guid thing) => owned.Contains(thing) ? things.GetValueOrDefault(thing) : null;

    public IEnumerable<Guid> OwnedThings => owned.Where(things.ContainsKey);

    public string NameOf(Guid thing) => things.GetValueOrDefault(thing)?.Name ?? thing.ToString();

    public IReadOnlySet<Guid> KindsOf(Guid thing) => StudyChangeReader.Reached(kindsAbove[thing], kindsAbove);

    public string? DeclaredTypeOf(Guid thing, string property) => KindsOf(thing)
        .Select(kind => things.GetValueOrDefault(kind)?.StatedValue(property)?.TypeInfo)
        .FirstOrDefault(type => type is not null);

    // A snapshot carries what a Thing states itself, so a value it only inherits is read from its nearest kind that has one.
    public JsonElement? ValueOf(SnapshotThing thing, string property) => StatedOn(thing, property) ?? InheritedValueOf(thing, property);

    public double? NumberOf(SnapshotThing thing, string property) => Number(ValueOf(thing, property));

    public double? InheritedNumberOf(SnapshotThing thing, string property) => Number(InheritedValueOf(thing, property));

    public static JsonElement? StatedOn(SnapshotThing thing, string property) =>
        thing.StatedValue(property)?.Value is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } value ? value : null;

    private JsonElement? InheritedValueOf(SnapshotThing thing, string property) => KindsOf(thing.Id)
        .Select(kind => things.GetValueOrDefault(kind)).OfType<SnapshotThing>()
        .Select(kind => StatedOn(kind, property))
        .FirstOrDefault(value => value is not null);

    private static double? Number(JsonElement? value) => value is { ValueKind: JsonValueKind.Number } number ? number.GetDouble() : null;

    public IEnumerable<Guid> TargetsAlong(Guid subject, Guid predicate) => relationships
        .Where(relationship => relationship.SubjectId == subject && relationship.PredicateId == predicate)
        .Select(relationship => relationship.TargetId)
        .Distinct();

    public ChangingSide LastChangedBy(AdjustableInputs inputs) =>
        TargetsAlong(submissionId, inputs.LastChangedBy.Id).Contains(inputs.ReviewingSide.Id) ? ChangingSide.Reviewing : ChangingSide.Submitter;
}

// The two reads behind a submitter's change: what the model lets a submitter change, which is the same for every
// submission, and the one study a request names.
public static class StudyChangeReader
{
    private const string NamedProperty = "namedProperty";
    private const string Lowest = "lowest";
    private const string Highest = "highest";
    private const string StepSize = "stepSize";
    private const string Maximum = "maximum";

    private static readonly Role[] InputRoles =
    [
        LandIntakeRoles.AdjustableBy, LandIntakeRoles.Submitter, LandIntakeRoles.HighestHeldBy, LandIntakeRoles.FallsBackTo,
        LandIntakeRoles.Requires, LandIntakeRoles.Along, LandIntakeRoles.Reaching, LandIntakeRoles.ResolvedAs, LandIntakeRoles.FormerlyResolvedAs,
        LandIntakeRoles.LastChangedBy, LandIntakeRoles.ReviewingSide,
    ];

    public static SubscriptionSelector InputsSelector() => new()
    {
        Ids = RoleBindings.Identifiers(InputRoles),
        Names = [RoleBindings.BindsPredicateName, FindingsReader.NamesPropertyOfPredicate],
        IncludeIsAncestors = false,
        Traverse =
        [
            RoleBindings.FollowBindings,
            new TraverseRule { PredicateRole = LandIntakeRoles.AdjustableBy.Id, Direction = "incoming" },
            new TraverseRule { PredicateRole = LandIntakeRoles.HighestHeldBy.Id },
            new TraverseRule { PredicateRole = LandIntakeRoles.FallsBackTo.Id },
            new TraverseRule { PredicateRole = LandIntakeRoles.Along.Id, Direction = "incoming" },
        ],
        Relationships =
        [
            RoleBindings.CarryBindings,
            new RelationshipRule { Predicate = FindingsReader.NamesPropertyOfPredicate },
            new RelationshipRule { PredicateRole = LandIntakeRoles.AdjustableBy.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.HighestHeldBy.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.FallsBackTo.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.Along.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.Reaching.Id },
            new RelationshipRule { PredicateRole = LandIntakeRoles.Requires.Id, Direction = "incoming" },
        ],
    };

    public static AdjustableInputs ReadInputs(SnapshotDocument snapshot)
    {
        SnapshotThing Bound(Role role) => snapshot.Bound(role) is [var only]
            ? only
            : throw new ModelNotSeededError(
                $"the role {role.Word} binds no single Thing, so what a submitter may change cannot be read. "
                + "Seed the model from the analysis templates.");

        var (adjustableBy, submitter) = (Bound(LandIntakeRoles.AdjustableBy), Bound(LandIntakeRoles.Submitter));
        var (highestHeldBy, fallsBackTo) = (Bound(LandIntakeRoles.HighestHeldBy), Bound(LandIntakeRoles.FallsBackTo));
        var (requires, along, reaching) =
            (Bound(LandIntakeRoles.Requires), Bound(LandIntakeRoles.Along), Bound(LandIntakeRoles.Reaching));
        var namesPropertyOf = IdentifiersNamed(snapshot, FindingsReader.NamesPropertyOfPredicate);
        var things = ById(snapshot);

        HashSet<Guid> Targets(Guid subject, params IEnumerable<Guid> predicates) =>
            [.. snapshot.Relationships.Where(edge => edge.SubjectId == subject && predicates.Contains(edge.PredicateId)).Select(edge => edge.TargetId)];
        HashSet<Guid> Subjects(Guid target, Guid predicate) =>
            [.. snapshot.Relationships.Where(edge => edge.TargetId == target && edge.PredicateId == predicate).Select(edge => edge.SubjectId)];

        string? PropertyNamedAlong(Guid subject, Guid predicate) => Targets(subject, predicate)
            .Select(name => things.GetValueOrDefault(name)?.StatedText(NamedProperty))
            .FirstOrDefault(property => property is not null);

        var properties = new Dictionary<Guid, AdjustableProperty>();
        var choices = new Dictionary<Guid, AdjustableChoice>();
        foreach (var marked in Subjects(submitter.Id, adjustableBy.Id).Select(id => things.GetValueOrDefault(id)).OfType<SnapshotThing>())
        {
            var wording = FormOptionsReader.WordsByLanguage(marked.StatedText(FormOptionsReader.WordingProperty));
            if (marked.StatedText(NamedProperty) is { } property)
                properties[marked.Id] = new AdjustableProperty(
                    marked.Id, property, Targets(marked.Id, namesPropertyOf),
                    marked.StatedNumber(Lowest), marked.StatedNumber(Highest), marked.StatedNumber(StepSize),
                    PropertyNamedAlong(marked.Id, highestHeldBy.Id), PropertyNamedAlong(marked.Id, fallsBackTo.Id), wording);
            else
                choices[marked.Id] = new AdjustableChoice(marked.Id, marked.Name ?? marked.Id.ToString(),
                [
                    .. Subjects(marked.Id, along.Id)
                        .Where(rule => things.GetValueOrDefault(rule)?.StatedWholeNumber(Maximum) == 1)
                        .Select(rule => new ChoiceRule(Subjects(rule, requires.Id), Targets(rule, reaching.Id))),
                ], wording);
        }
        return new AdjustableInputs(
            properties, choices, Bound(LandIntakeRoles.ResolvedAs), Bound(LandIntakeRoles.FormerlyResolvedAs),
            Bound(LandIntakeRoles.LastChangedBy), Bound(LandIntakeRoles.ReviewingSide));
    }

    // Owners are found upwards from what is changed, because everything a study has is far more than one request changes.
    public static SubscriptionSelector StudySelector(string submissionId, IEnumerable<StudyChange?> changes, AdjustableInputs inputs)
    {
        var asked = changes.OfType<StudyChange>().ToList();
        return new SubscriptionSelector
        {
            Ids =
            [
                .. new[]
                {
                    Of(submissionId, SubmissionFragmentComposer.SiteRole), Of(submissionId, SubmissionFragmentComposer.StudyRole),
                    Of(submissionId, SubmissionFragmentComposer.SubmissionRole), Of(submissionId, SubmissionFragmentComposer.ContactRole),
                }.Concat(asked.SelectMany(change => new[] { change.ThingId, change.ChosenId }).OfType<Guid>()).Append(inputs.ReviewingSide.Id).Distinct(),
            ],
            Names = [PlatformPredicates.Is, SubmissionFragmentComposer.HasPredicateName],
            Traverse =
            [
                new TraverseRule { Predicate = SubmissionFragmentComposer.HasPredicateName, Direction = "incoming", Depth = int.MaxValue },
                new TraverseRule { Predicate = inputs.ResolvedAs.Id.ToString() },
            ],
            Relationships =
            [
                new RelationshipRule { Predicate = PlatformPredicates.Is },
                new RelationshipRule { Predicate = SubmissionFragmentComposer.HasPredicateName, Direction = "incoming" },
                .. DecisionRules(inputs),
                new RelationshipRule { Predicate = inputs.LastChangedBy.Id.ToString() },
                .. asked.Select(change => change.InputId).OfType<Guid>().Where(inputs.Choices.ContainsKey).Distinct()
                    .Select(predicate => new RelationshipRule { Predicate = predicate.ToString() }),
            ],
        };
    }

    public static SubscriptionSelector SubmissionOfSelector(Guid site) => new()
    {
        Ids = [site],
        IncludeIsAncestors = false,
        IncludeRelationships = false,
        Traverse = [new TraverseRule { PredicateRole = LandIntakeRoles.ProposedSite.Id, Direction = "incoming" }],
    };

    public static string? SubmissionIdOf(SnapshotDocument snapshot, Guid site) => snapshot.Things
        .Select(thing => thing.StatedText(SubmissionFragmentComposer.SubmissionIdProperty)).OfType<string>()
        .FirstOrDefault(submissionId => Of(submissionId, SubmissionFragmentComposer.SiteRole) == site);

    public static SubscriptionSelector DecisionSelector(string submissionId, AdjustableInputs inputs) => new()
    {
        Ids = [Of(submissionId, SubmissionFragmentComposer.SubmissionRole)],
        IncludeIsAncestors = false,
        Traverse = [new TraverseRule { Predicate = inputs.ResolvedAs.Id.ToString() }],
        Relationships = [.. DecisionRules(inputs)],
    };

    public static SubscriptionSelector StudyAloneSelector(string submissionId) => new()
    {
        Ids =
        [
            Of(submissionId, SubmissionFragmentComposer.SiteRole), Of(submissionId, SubmissionFragmentComposer.StudyRole),
            Of(submissionId, SubmissionFragmentComposer.ContactRole),
        ],
        IncludeIsAncestors = false,
        IncludeRelationships = false,
    };

    // Null where the model holds no site for the reference, which is also how a cleared submission reads.
    public static HeldStudy? ReadStudy(SnapshotDocument snapshot, string submissionId)
    {
        var site = Of(submissionId, SubmissionFragmentComposer.SiteRole);
        var things = ById(snapshot);
        return things.ContainsKey(site) ? Read(snapshot, submissionId, things) : null;
    }

    public static HeldStudy ReadDecision(SnapshotDocument snapshot, string submissionId) => Read(snapshot, submissionId, ById(snapshot));

    private static HeldStudy Read(SnapshotDocument snapshot, string submissionId, Dictionary<Guid, SnapshotThing> things)
    {
        ILookup<Guid, Guid> Along(string predicate)
        {
            var named = IdentifiersNamed(snapshot, predicate);
            return snapshot.Relationships.Where(edge => named.Contains(edge.PredicateId)).ToLookup(edge => edge.SubjectId, edge => edge.TargetId);
        }

        var owned = Reached(
            [Of(submissionId, SubmissionFragmentComposer.SiteRole), Of(submissionId, SubmissionFragmentComposer.StudyRole)],
            Along(SubmissionFragmentComposer.HasPredicateName));
        return new HeldStudy(
            Of(submissionId, SubmissionFragmentComposer.SubmissionRole),
            things.GetValueOrDefault(Of(submissionId, SubmissionFragmentComposer.ContactRole))?.StatedText(FindingsReader.EmailAddressProperty),
            things, owned, Along(PlatformPredicates.Is), snapshot.Relationships);
    }

    internal static IReadOnlySet<Guid> Reached(IEnumerable<Guid> from, ILookup<Guid, Guid> steps)
    {
        var reached = new HashSet<Guid>(from);
        var waiting = new Queue<Guid>(reached);
        while (waiting.TryDequeue(out var next))
            foreach (var further in steps[next])
                if (reached.Add(further)) waiting.Enqueue(further);
        return reached;
    }

    internal static IEnumerable<RelationshipRule> DecisionRules(AdjustableInputs inputs) =>
    [
        new RelationshipRule { Predicate = inputs.ResolvedAs.Id.ToString() },
        new RelationshipRule { Predicate = inputs.FormerlyResolvedAs.Id.ToString() },
    ];

    private static Guid Of(string submissionId, string role) => StableIdentity.Derive(submissionId, role);

    private static HashSet<Guid> IdentifiersNamed(SnapshotDocument snapshot, string name) =>
        [.. snapshot.Things.Where(thing => thing.Name == name).Select(thing => thing.Id)];

    private static Dictionary<Guid, SnapshotThing> ById(SnapshotDocument snapshot) =>
        snapshot.Things.DistinctBy(thing => thing.Id).ToDictionary(thing => thing.Id);
}
