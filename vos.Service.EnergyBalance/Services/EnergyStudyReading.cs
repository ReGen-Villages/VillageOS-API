using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.EnergyBalance.Services;

public sealed class EnergyStudyReading
{
    private const int HoursPerDay = 24;

    private static readonly IReadOnlyList<Role> RolesNeeded =
        [LandIntakeRoles.StudiedSite, PlatformRoles.Holding, EnergyBalanceRoles.DayHour, .. EnergyBalanceRoles.Elements];

    private EnergyStudyReading(SnapshotDocument snapshot, Guid studyId)
    {
        Study = snapshot.Things.FirstOrDefault(thing => thing.Id == studyId)
            ?? throw new NodeFailedException($"The model holds no study {studyId}, so there is no energy balance to work out.");

        var bound = RolesNeeded.ToDictionary(role => role, role => snapshot.Bound(role) is [var thing] ? thing.Id : (Guid?)null);
        var isPredicate = snapshot.Things.FirstOrDefault(thing => thing.Name == PlatformPredicates.Is)?.Id;
        var missing = bound.Where(role => role.Value is null).Select(role => role.Key.Word).Concat(isPredicate is null ? [PlatformPredicates.Is] : []).ToList();
        if (missing.Count > 0)
            throw new NodeFailedException($"The model declares no {string.Join(", ", missing)}, so no energy balance can be worked out.");

        var kindsOf = snapshot.Relationships.Where(edge => edge.PredicateId == isPredicate).ToLookup(edge => edge.SubjectId, edge => edge.TargetId);
        var held = snapshot.Relationships.Where(edge => edge.SubjectId == studyId && edge.PredicateId == bound[PlatformRoles.Holding])
            .Select(edge => edge.TargetId).ToHashSet();

        Elements = EnergyBalanceRoles.Elements
            .Select(role => (Role: role, Thing: snapshot.Things.FirstOrDefault(
                thing => held.Contains(thing.Id) && kindsOf[thing.Id].Contains(bound[role]!.Value))))
            .Where(element => element.Thing is not null)
            .ToDictionary(element => element.Role, element => element.Thing!);
        Shape = ShapeOf([.. snapshot.Things.Where(thing => kindsOf[thing.Id].Contains(bound[EnergyBalanceRoles.DayHour]!.Value))]);
    }

    public SnapshotThing Study { get; }

    // A study of a surveyed site holds none.
    public IReadOnlyDictionary<Role, SnapshotThing> Elements { get; }

    public DemandShape Shape { get; }

    public static EnergyStudyReading Of(SnapshotDocument snapshot, Guid studyId) => new(snapshot, studyId);

    // The study's elements are reached before its site, so that walk does not go on to what the site holds.
    public static SubscriptionSelector Selector(Guid studyId) => new()
    {
        Ids = [studyId, .. RoleBindings.Identifiers(RolesNeeded)],
        Names = [RoleBindings.BindsPredicateName, PlatformPredicates.Is],
        BoundTypes = RoleBindings.Identifiers(EnergyBalanceRoles.DayHour),
        Traverse =
        [
            new TraverseRule { PredicateRole = PlatformRoles.Holding.Id },
            new TraverseRule { PredicateRole = LandIntakeRoles.StudiedSite.Id },
            RoleBindings.FollowBindings,
        ],
        Relationships =
        [
            RoleBindings.CarryBindings,
            new RelationshipRule { Predicate = PlatformPredicates.Is },
            new RelationshipRule { PredicateRole = LandIntakeRoles.StudiedSite.Id },
            new RelationshipRule { PredicateRole = PlatformRoles.Holding.Id },
        ],
    };

    private static DemandShape ShapeOf(IReadOnlyList<SnapshotThing> hours)
    {
        var shareByHour = hours
            .Select(hour => (Hour: hour.StatedNumber(EnergyBalanceNames.HourOfDay), Share: hour.StatedNumber(EnergyBalanceNames.DemandShareOfDay)))
            .Where(hour => hour.Hour is not null && hour.Share is not null)
            .OrderBy(hour => hour.Hour)
            .ToList();
        if (!shareByHour.Select(hour => hour.Hour!.Value).SequenceEqual(Enumerable.Range(0, HoursPerDay).Select(hour => (double)hour)))
            throw new NodeFailedException($"The model does not state the demand of each of the {HoursPerDay} hours of a day once, so no energy balance can be worked out.");
        return new DemandShape([.. shareByHour.Select(hour => hour.Share!.Value)]);
    }
}
