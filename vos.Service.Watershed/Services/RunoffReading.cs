using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Watershed.Terrain;

namespace vos.Service.Watershed.Services;

public sealed record RunoffReading(IReadOnlyList<RunoffClassRule> Classes, IReadOnlyDictionary<long, DesignStormRain> StormsByReturnPeriodYears)
{
    private const int PlacesDeep = 8;

    private static readonly Role[] Kinds = [LandIntakeRoles.RunoffClass, LandIntakeRoles.RunoffClassAlternative, .. RainfallReading.Kinds];

    public static SubscriptionSelector Selector(Guid site) => new()
    {
        Ids = [site, .. RoleBindings.Identifiers([.. Kinds, LandIntakeRoles.AlternativeOf, .. RainfallReading.Relationships])],
        Names = [RoleBindings.BindsPredicateName, PlatformPredicates.Is],
        BoundTypes = RoleBindings.Identifiers(Kinds),
        Traverse =
        [
            new TraverseRule { PredicateRole = LandIntakeRoles.PlaceNesting.Id, Direction = "outgoing", Depth = PlacesDeep },
            RoleBindings.FollowBindings,
        ],
    };

    public static RunoffReading? Read(SnapshotDocument snapshot, Guid site, double longitude)
    {
        IEnumerable<Guid> Along(Guid subject, Guid? predicate) => snapshot.Relationships
            .Where(edge => edge.SubjectId == subject && edge.PredicateId == predicate).Select(edge => edge.TargetId);
        IReadOnlyDictionary<string, double> ConditionsOf(SnapshotThing thing) => RunoffClassRules.Known.Keys
            .Where(condition => thing.StatedNumber(condition) is not null)
            .ToDictionary(condition => condition, condition => thing.StatedNumber(condition)!.Value);

        Guid? alternativeOf = snapshot.Bound(LandIntakeRoles.AlternativeOf) is [var bound] ? bound.Id : null;
        var alternatives = RoleMembers.Of(snapshot, LandIntakeRoles.RunoffClassAlternative);
        var classes = RoleMembers.Of(snapshot, LandIntakeRoles.RunoffClass)
            .Where(runoffClass => runoffClass.StatedWholeNumber("order") is not null && runoffClass.StatedWholeNumber("gridCode") is not null)
            .Select(runoffClass => new RunoffClassRule(
                runoffClass.StatedWholeNumber("order")!.Value, runoffClass.StatedWholeNumber("gridCode")!.Value, ConditionsOf(runoffClass),
                [.. alternatives.Where(alternative => Along(alternative.Id, alternativeOf).Contains(runoffClass.Id)).Select(ConditionsOf)]))
            .ToList();

        return classes.Count > 0 && RainfallReading.Read(snapshot, site, longitude) is { } rainfall
            ? new RunoffReading(classes, rainfall.StormsByReturnPeriodYears)
            : null;
    }
}
