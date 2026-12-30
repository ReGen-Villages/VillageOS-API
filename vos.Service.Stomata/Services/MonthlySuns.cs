using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.StableIdentifiers;

namespace vos.Service.Stomata.Services;

public sealed class MonthlySuns
{
    public const string NoonHeightProperty = "noonHeightDegrees";
    public const string SunriseBearingProperty = "sunriseBearingDegrees";
    public const string SunsetBearingProperty = "sunsetBearingDegrees";
    public const string SunriseHourProperty = "sunriseHour";
    public const string SunsetHourProperty = "sunsetHour";

    private const int DayTheMonthIsWorkedOutFor = 15;

    private readonly Guid _site;
    private readonly Guid _kind;
    private readonly MonthsOfTheYear _months;

    private MonthlySuns(Guid site, Guid kind, MonthsOfTheYear months) => (_site, _kind, _months) = (site, kind, months);

    // Derived from the site and the month, so two runs that both find no Thing for a month make the same one.
    public static Guid RowOf(Guid site, Guid month) => StableIdentifier.DeriveVersion5(site, $"monthlySun:{month}");

    public static MonthlySuns? From(SnapshotDocument snapshot, Guid site, out string? lacking)
    {
        var missing = new List<string>();
        var kind = MonthsOfTheYear.Bound(snapshot, StomataRoles.MonthlySun, missing);
        var months = MonthsOfTheYear.From(snapshot, missing);
        lacking = missing.Count == 0 ? null : string.Join(", ", missing);
        return lacking is null ? new MonthlySuns(site, kind, months) : null;
    }

    private static RelationshipRule HoldingASun => new()
    {
        PredicateRole = PlatformRoles.Holding.Id, FarEndRole = StomataRoles.MonthlySun.Id,
    };

    public SubscriptionSelector WhichTheSiteHolds => new() { Ids = [_site], Relationships = [HoldingASun] };

    // By identifier, because following what a site holds would bring in its buildings and parcels as well.
    public SubscriptionSelector WhatTheyState(SnapshotDocument whichTheSiteHolds) => new()
    {
        Ids = [_site, .. whichTheSiteHolds.Relationships.Where(edge => edge.SubjectId == _site).Select(edge => edge.TargetId)],
        Relationships =
        [
            HoldingASun,
            new RelationshipRule { PredicateRole = StomataRoles.ForMonth.Id },
            new RelationshipRule { Predicate = PlatformPredicates.Is },
        ],
    };

    // The write is null when the site already holds every month as it should be.
    public (object? Write, IReadOnlyList<(Guid Row, string Property)> NoLongerKnown) ChangesTo(
        SnapshotDocument held, int year, double latitude, double longitude, TimeSpan? utcOffset)
    {
        var heldById = held.Things.ToDictionary(thing => thing.Id);
        var edgesHeld = RelationshipEnds.HeldIn(held);
        var siteName = heldById.GetValueOrDefault(_site)?.Name ?? _site.ToString();
        var things = new List<object>();
        var relationships = new List<RelationshipEnds>();
        var noLongerKnown = new List<(Guid, string)>();
        void Relate(Guid subject, Guid predicate, Guid target)
        {
            var edge = new RelationshipEnds(subject, predicate, target);
            if (!edgesHeld.Contains(edge)) relationships.Add(edge);
        }

        foreach (var (month, order) in _months.InOrder.Select((month, at) => (month, at + 1)))
        {
            var row = _months.HeldFor(month.Id, _site, _kind, RowOf(_site, month.Id), edgesHeld);
            var holds = heldById.GetValueOrDefault(row);
            var figures = FiguresOf(SunPath.On(new DateOnly(year, order, DayTheMonthIsWorkedOutFor), latitude, longitude, utcOffset));
            noLongerKnown.AddRange(figures.Where(figure => figure.Value is null && holds?.StatedNumber(figure.Property) is not null)
                .Select(figure => (row, figure.Property)));
            var changed = figures.Where(figure => figure.Value is not null && holds?.StatedNumber(figure.Property) != figure.Value)
                .ToDictionary(figure => figure.Property, figure => new { typeInfo = "vos.Double", value = figure.Value!.Value });
            if (changed.Count > 0) things.Add(new { Id = row, Name = holds?.Name ?? $"{siteName} {month.Name} sun", Properties = changed });
            Relate(_site, _months.Has, row);
            Relate(row, _months.Is, _kind);
            Relate(row, _months.ForMonth, month.Id);
        }

        return (things.Count == 0 && relationships.Count == 0
            ? null
            : new { Name = $"{siteName} monthly sun", Things = things, Relationships = relationships }, noLongerKnown);
    }

    private static IReadOnlyList<(string Property, double? Value)> FiguresOf(DaysSun sun) =>
    [
        (NoonHeightProperty, sun.NoonHeightDegrees), (SunriseBearingProperty, sun.SunriseBearingDegrees),
        (SunsetBearingProperty, sun.SunsetBearingDegrees), (SunriseHourProperty, sun.SunriseHour), (SunsetHourProperty, sun.SunsetHour),
    ];
}
