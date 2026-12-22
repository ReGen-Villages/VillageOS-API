using vos.Service.Shared.Subscriptions;
using vos.StableIdentifiers;

namespace vos.Service.Stomata.Services;

public sealed class MonthlyPrevailingWinds
{
    private readonly record struct Edge(Guid Subject, Guid Predicate, Guid Target);

    private readonly Guid _study;
    private readonly Guid _kind;
    private readonly Guid _prevailsFrom;
    private readonly MonthsOfTheYear _months;
    private readonly HashSet<Guid> _thingsHeld;
    private readonly HashSet<Edge> _edgesHeld;

    private MonthlyPrevailingWinds(Guid study, Guid kind, Guid prevailsFrom, MonthsOfTheYear months, SnapshotDocument snapshot)
    {
        _study = study;
        _kind = kind;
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
        var kind = MonthsOfTheYear.Bound(snapshot, StomataRoles.MonthlyPrevailingWind, missing);
        var prevailsFrom = MonthsOfTheYear.Bound(snapshot, StomataRoles.PrevailsFrom, missing);
        MonthsOfTheYear.Bound(snapshot, StomataRoles.WindDirectionSector, missing);
        var months = MonthsOfTheYear.From(snapshot, missing);

        lacking = missing.Count == 0 ? null : string.Join(", ", missing);
        return lacking is null ? new MonthlyPrevailingWinds(study, kind, prevailsFrom, months, snapshot) : null;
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

        foreach (var (month, order) in _months.InOrder.Select((month, index) => (month, index + 1)))
        {
            var row = RowOf(_study, month.Id);
            if (!_thingsHeld.Contains(row)) things.Add(new { Id = row, Name = $"{studyName} {month.Name} prevailing wind" });
            Relate(_study, _months.Has, row);
            Relate(row, _months.Is, _kind);
            Relate(row, _months.ForMonth, month.Id);

            Guid? prevailing = sectorByMonth.TryGetValue(order, out var sector) ? sector : null;
            if (prevailing is { } named) Relate(row, _prevailsFrom, named);
            retractions.AddRange(_edgesHeld.Where(edge => edge.Subject == row && edge.Predicate == _prevailsFrom && edge.Target != prevailing));
        }

        return things.Count == 0 && relationships.Count == 0 && retractions.Count == 0
            ? null
            : new { Name = $"{studyName} monthly prevailing wind", Things = things, Relationships = relationships, Retractions = retractions };
    }
}
