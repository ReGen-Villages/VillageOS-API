using System.Text.Json;
using vos.Service.Intake.Models;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

// The predicates are read by the names the land-intake template declares them with.
public static class StudyStepsReader
{
    public const string StartsWithPredicate = "startsWith";
    public const string FollowedByPredicate = "followedBy";
    public const string ShowsPredicate = "shows";
    public const string OpensWhenPredicate = "opensWhen";
    public const string WordingProperty = "wording";

    private static readonly string[] ChainPredicates = [StartsWithPredicate, FollowedByPredicate, ShowsPredicate, OpensWhenPredicate];

    public static Role? OfferedEdition(Guid? roleId) =>
        LandIntakeRoles.StudyEditions.FirstOrDefault(edition => edition.Id == roleId);

    // The roles are followed to what they bind first, so the chain is walked from the edition and reaches the pages.
    public static SubscriptionSelector Selector(Role edition, Guid? contactId, Guid? studyId) => new()
    {
        Ids =
        [
            edition.Id,
            .. LandIntakeRoles.SubmitterPages.Select(page => page.Id),
            .. new[] { contactId, studyId }.OfType<Guid>(),
        ],
        Names = [RoleBindings.BindsPredicateName, .. ChainPredicates],
        Traverse =
        [
            RoleBindings.FollowBindings,
            new TraverseRule { Predicate = StartsWithPredicate, Direction = "outgoing", Depth = 1 },
            new TraverseRule { Predicate = FollowedByPredicate, Direction = "outgoing", Depth = int.MaxValue },
            new TraverseRule { Predicate = ShowsPredicate, Direction = "outgoing", Depth = 1 },
            new TraverseRule { Predicate = OpensWhenPredicate, Direction = "outgoing", Depth = 1 },
        ],
        IncludeIsAncestors = false,
        IncludeRelationships = true,
        Relationships =
        [
            .. ChainPredicates.Prepend(RoleBindings.BindsPredicateName)
                .Select(predicate => new RelationshipRule { Predicate = predicate, Direction = "outgoing" }),
        ],
    };

    public static StudySteps Read(JsonElement snapshot, Role edition, Guid? studyId)
    {
        var things = FindingsReader.Things(snapshot).ToList();
        var editions = FindingsReader.Bound(snapshot, things, edition);
        if (editions.Length != 1)
            throw new ModelNotSeededError(
                $"the role {edition.Word} binds {editions.Length} Things where it binds one study edition. "
                + "Seed the model from the land-intake template.");

        var named = new Dictionary<Guid, JsonElement>();
        foreach (var thing in things) named.TryAdd(FindingsReader.Identifier(thing), thing);
        var chain = new Chain(snapshot, things);
        var pageRoles = new Dictionary<Guid, Guid>();
        foreach (var page in LandIntakeRoles.SubmitterPages)
        foreach (var bound in FindingsReader.Bound(snapshot, things, page))
            pageRoles.TryAdd(FindingsReader.Identifier(bound), page.Id);

        var steps = new List<StudyStep>();
        var visited = new HashSet<Guid>();
        var previousOpens = true;
        for (var step = chain.Next(FindingsReader.Identifier(editions[0]), StartsWithPredicate);
             step is { } stepId && visited.Add(stepId);
             step = chain.Next(stepId, FollowedByPredicate))
        {
            var opens = previousOpens
                        && (steps.Count == 0 || studyId is not null)
                        && GateHolds(chain.Next(stepId, OpensWhenPredicate));
            var shown = chain.Next(stepId, ShowsPredicate);
            steps.Add(new StudyStep(
                shown is { } page && pageRoles.TryGetValue(page, out var role) ? role : null,
                Wording(named.GetValueOrDefault(stepId)),
                opens));
            previousOpens = opens;
        }

        return new StudySteps(Wording(editions[0]), steps);

        bool GateHolds(Guid? gate) =>
            gate is not { } range
            || (studyId is { } study
                && named.TryGetValue(range, out var rangeThing)
                && FindingsReader.HoldsState(things, study, FindingsReader.FieldText(rangeThing, "Name")));
    }

    private static Dictionary<string, string> Wording(JsonElement thing) =>
        thing.ValueKind == JsonValueKind.Object && FindingsReader.PropertyText(thing, WordingProperty) is { } text
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? new Dictionary<string, string>()
            : new Dictionary<string, string>();

    private sealed class Chain
    {
        private readonly Dictionary<string, HashSet<Guid>> _predicates;
        private readonly List<(Guid Subject, Guid Predicate, Guid Target)> _edges;

        public Chain(JsonElement snapshot, List<JsonElement> things)
        {
            _predicates = ChainPredicates.ToDictionary(
                name => name,
                name => things.Where(thing => FindingsReader.FieldText(thing, "Name") == name).Select(FindingsReader.Identifier).ToHashSet());
            _edges =
            [
                .. FindingsReader.Relationships(snapshot).Select(edge => (
                    FindingsReader.Field(edge, "SubjectId"), FindingsReader.Field(edge, "PredicateId"), FindingsReader.Field(edge, "TargetId"))),
            ];
        }

        public Guid? Next(Guid subject, string predicate) =>
            _edges.Where(edge => edge.Subject == subject && _predicates[predicate].Contains(edge.Predicate))
                .Select(edge => (Guid?)edge.Target)
                .FirstOrDefault();
    }
}
