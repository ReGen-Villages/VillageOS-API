using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Stomata.Services;

// What a Thing for each month is written with: the months in calendar order, and the predicates that hold it, type it and name its month.
public sealed record MonthsOfTheYear(IReadOnlyList<SnapshotThing> InOrder, Guid Has, Guid Is, Guid ForMonth)
{
    public const string OrderProperty = "order";
    public const string MonthsStatingEachOrder = "a month stating each order from 1 to 12";

    public static MonthsOfTheYear From(SnapshotDocument snapshot, List<string> missing)
    {
        var forMonth = Bound(snapshot, StomataRoles.ForMonth, missing);
        var has = Bound(snapshot, PlatformRoles.Holding, missing);
        var isPredicate = Guid.Empty;
        if (snapshot.Things.Where(thing => thing.Name == PlatformPredicates.Is).ToList() is [var named]) isPredicate = named.Id;
        else missing.Add(PlatformPredicates.Is);

        var months = RoleMembers.Of(snapshot, StomataRoles.MonthOfTheYear)
            .Select(month => (Order: OrderOf(month), Month: month))
            .Where(month => month.Order is >= 1 and <= 12)
            .OrderBy(month => month.Order)
            .ToList();
        if (Bound(snapshot, StomataRoles.MonthOfTheYear, missing) != Guid.Empty
            && (months.Select(month => month.Order).Distinct().Count() != 12 || months.Count != 12))
            missing.Add(MonthsStatingEachOrder);

        return new([.. months.Select(month => month.Month)], has, isPredicate, forMonth);
    }

    // Not by the derived identifier alone, because a promotion gives every Thing it copies a new one.
    public Guid HeldFor(Guid month, Guid owner, Guid kind, Guid derived, IReadOnlySet<RelationshipEnds> edgesHeld)
    {
        var held = edgesHeld
            .Where(edge => edge.Subject == owner && edge.Predicate == Has
                && edgesHeld.Contains(new RelationshipEnds(edge.Target, Is, kind)) && edgesHeld.Contains(new RelationshipEnds(edge.Target, ForMonth, month)))
            .Select(edge => edge.Target)
            .ToList();
        return held.Count == 0 || held.Contains(derived) ? derived : held.Min();
    }

    public static Guid Bound(SnapshotDocument snapshot, Role role, List<string> missing)
    {
        if (snapshot.Bound(role) is [var bound]) return bound.Id;
        missing.Add(role.Word);
        return Guid.Empty;
    }

    private static int? OrderOf(SnapshotThing month) =>
        month.StatedValue(OrderProperty) is { Value.ValueKind: JsonValueKind.Number } held && held.Value.TryGetInt32(out var order) ? order : null;
}
