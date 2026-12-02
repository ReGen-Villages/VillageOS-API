using System.Text.Json;
using vos.Service.Shared.Roles;

namespace vos.Service.Shared.Subscriptions;

// Calls start the arrival margin more than the window apart, so delays on the way never bring two closer than the provider allows.
public sealed record ProviderBudget(Guid Id, string Name, int RequestCount, TimeSpan Window, TimeSpan ArrivalMargin)
{
    public TimeSpan WindowWithMargin => Window + ArrivalMargin;
}

public sealed record ProviderBudgetsRead(IReadOnlyList<ProviderBudget> Budgets, string? UnreadableBudgetName);

// Found through the `licence` and `holding` roles, so a model may call both predicates whatever it likes.
public static class ProviderBudgets
{
    public const string RequestCountProperty = "requestCount";
    public const string WindowSecondsProperty = "windowSeconds";
    public const string ArrivalMarginSecondsProperty = "arrivalMarginSeconds";

    public static readonly IReadOnlyList<Guid> RoleIds = [PlatformRoles.Licence.Id, PlatformRoles.Holding.Id];

    public static readonly IReadOnlyList<TraverseRule> TraverseRules =
    [
        new() { PredicateRole = PlatformRoles.Licence.Id },
        new() { PredicateRole = PlatformRoles.Holding.Id },
    ];

    public static readonly IReadOnlyList<RelationshipRule> RelationshipRules =
    [
        new() { PredicateRole = PlatformRoles.Licence.Id, Direction = "outgoing" },
        new() { PredicateRole = PlatformRoles.Holding.Id, Direction = "outgoing" },
    ];

    public static SubscriptionSelector Selector(Guid endpointId) => new()
    {
        Ids = [endpointId, .. RoleIds],
        Names = [PlatformPredicates.Is, RoleBindings.BindsPredicateName],
        Traverse =
        [
            new TraverseRule { Predicate = PlatformPredicates.Is, Depth = TemplateChain.Depth },
            .. TraverseRules,
            RoleBindings.FollowBindings,
        ],
        IncludeRelationships = true,
        Relationships =
        [
            new RelationshipRule { Predicate = PlatformPredicates.Is, Direction = "outgoing" },
            new RelationshipRule { Predicate = RoleBindings.BindsPredicateName, Direction = "outgoing" },
            .. RelationshipRules,
        ],
    };

    public static ProviderBudgetsRead Resolve(SnapshotDocument snapshot, Guid endpointId)
    {
        var licencePredicates = BoundIds(snapshot, PlatformRoles.Licence);
        var holdingPredicates = BoundIds(snapshot, PlatformRoles.Holding);
        if (licencePredicates.Count == 0 || holdingPredicates.Count == 0) return new([], null);

        var thingsById = snapshot.Things.ToDictionary(thing => thing.Id);
        var licences = Targets(snapshot, TemplateChain.From(snapshot, endpointId, thingsById), licencePredicates);
        var budgets = new List<ProviderBudget>();
        foreach (var heldId in Targets(snapshot, licences, holdingPredicates))
        {
            if (!thingsById.TryGetValue(heldId, out var held)
                || (!States(held, RequestCountProperty) && !States(held, WindowSecondsProperty)))
                continue;

            var name = held.Name ?? heldId.ToString();
            var count = held.StatedWholeNumber(RequestCountProperty);
            var seconds = held.StatedWholeNumber(WindowSecondsProperty);
            var marginSeconds = held.StatedNumber(ArrivalMarginSecondsProperty);
            if (count is not (> 0 and <= int.MaxValue) || seconds is not > 0 || marginSeconds is not >= 0)
                return new([], name);
            budgets.Add(new ProviderBudget(
                heldId, name, (int)count.Value, TimeSpan.FromSeconds(seconds.Value), TimeSpan.FromSeconds(marginSeconds.Value)));
        }
        return new(budgets, null);
    }

    private static bool States(SnapshotThing thing, string property) =>
        thing.StatedValue(property) is { Value.ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) };

    private static HashSet<Guid> BoundIds(SnapshotDocument snapshot, Role role) =>
        [.. snapshot.Bound(role).Select(thing => thing.Id)];

    private static List<Guid> Targets(SnapshotDocument snapshot, IEnumerable<Guid> subjects, IReadOnlySet<Guid> predicates)
    {
        var from = subjects.ToHashSet();
        return [.. snapshot.Relationships
            .Where(edge => from.Contains(edge.SubjectId) && predicates.Contains(edge.PredicateId))
            .Select(edge => edge.TargetId)
            .Distinct()];
    }
}
