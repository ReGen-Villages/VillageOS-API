using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.StableIdentifiers;

namespace vos.Service.Stomata.Services;

public sealed class MonthlyPrevailingWinds
{
    public const string OrderProperty = "order";
    public const string MonthsStatingEachOrder = "a month stating each order from 1 to 12";

    private readonly record struct Edge(Guid Subject, Guid Predicate, Guid Target);

    private readonly Guid _study;
    private readonly Guid _kind;
    private readonly Guid _has;
    private readonly Guid _is;
    private readonly Guid _forMonth;
    private readonly Guid _prevailsFrom;
    private readonly IReadOnlyList<SnapshotThing> _months;
    private readonly HashSet<Guid> _thingsHeld;
    private readonly HashSet<Edge> _edgesHeld;

    private MonthlyPrevailingWinds(
        Guid study, Guid kind, Guid has, Guid isPredicate, Guid forMonth, Guid prevailsFrom, IReadOnlyList<SnapshotThing> months,
        SnapshotDocument snapshot)
    {
        _study = study;
        _kind = kind;
        _has = has;
        _is = isPredicate;
        _forMonth = forMonth;
        _prevailsFrom = prevailsFrom;
        _months = months;
        _thingsHeld = [.. snapshot.Things.Select(thing => thing.Id)];
        _edgesHeld = [.. snapshot.Relationships.Select(edge => new Edge(edge.SubjectId, edge.PredicateId, edge.TargetId))];
    }

    // Derived from the study and the month, so every run finds the Things the first one made.
    public static Guid RowOf(Guid study, Guid month) => StableIdentifier.DeriveVersion5(study, $"monthlyPrevailingWind:{month}");

    public static MonthlyPrevailingWinds? From(SnapshotDocument snapshot, Guid study, out string? lacking)
    {
        var missing = new List<string>();
        Guid Bound(Role role)
        {
            if (snapshot.Bound(role) is [var bound]) return bound.Id;
            missing.Add(role.Word);
            return Guid.Empty;
        }
        Guid Named(string name)
        {
            if (snapshot.Things.Where(thing => thing.Name == name).ToList() is [var named]) return named.Id;
            missing.Add(name);
            return Guid.Empty;
        }

        var kind = Bound(StomataRoles.MonthlyPrevailingWind);
        var forMonth = Bound(StomataRoles.ForMonth);
        var prevailsFrom = Bound(StomataRoles.PrevailsFrom);
        Bound(StomataRoles.WindDirectionSector);
        var has = Bound(PlatformRoles.Holding);
        var isPredicate = Named(PlatformPredicates.Is);
        var months = RoleMembers.Of(snapshot, StomataRoles.MonthOfTheYear)
            .Select(month => (Order: OrderOf(month), Month: month))
            .Where(month => month.Order is >= 1 and <= 12)
            .OrderBy(month => month.Order)
            .ToList();
        if (months.Select(month => month.Order).Distinct().Count() != 12 || months.Count != 12)
            missing.Add(StomataRoles.MonthOfTheYear.Word);

        lacking = missing.Count == 0 ? null : string.Join(", ", missing);
        return lacking is null
            ? new MonthlyPrevailingWinds(study, kind, has, isPredicate, forMonth, prevailsFrom, [.. months.Select(month => month.Month)], snapshot)
            : null;
    }

    // Null when the model already holds every month as it should be.
    public object? Write(string studyName, IReadOnlyDictionary<int, Guid> sectorByMonth)
    {
        var things = new List<object>();
        var relationships = new List<Edge>();
        var retractions = new List<Edge>();
        void Relate(Guid subject, Guid predicate, Guid target)
        {
            var edge = new Edge(subject, predicate, target);
            if (!_edgesHeld.Contains(edge)) relationships.Add(edge);
        }

        foreach (var (month, order) in _months.Select((month, index) => (month, index + 1)))
        {
            var row = RowOf(_study, month.Id);
            if (!_thingsHeld.Contains(row)) things.Add(new { Id = row, Name = $"{studyName} {month.Name} prevailing wind" });
            Relate(_study, _has, row);
            Relate(row, _is, _kind);
            Relate(row, _forMonth, month.Id);

            Guid? prevailing = sectorByMonth.TryGetValue(order, out var sector) ? sector : null;
            if (prevailing is { } named) Relate(row, _prevailsFrom, named);
            retractions.AddRange(_edgesHeld.Where(edge => edge.Subject == row && edge.Predicate == _prevailsFrom && edge.Target != prevailing));
        }

        return things.Count == 0 && relationships.Count == 0 && retractions.Count == 0
            ? null
            : new { Name = $"{studyName} monthly prevailing wind", Things = things, Relationships = relationships, Retractions = retractions };
    }

    private static int? OrderOf(SnapshotThing month) =>
        month.Properties.TryGetValue(OrderProperty, out var held) && held.Value.ValueKind == JsonValueKind.Number && held.Value.TryGetInt32(out var order)
            ? order
            : null;
}
