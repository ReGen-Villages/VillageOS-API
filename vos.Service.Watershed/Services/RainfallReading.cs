using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Watershed.Terrain;

namespace vos.Service.Watershed.Services;

// The rain table that applies where the site lies, and the storms it holds rain for.
public sealed record RainfallReading(Guid Table, IReadOnlyDictionary<long, DesignStormRain> StormsByReturnPeriodYears)
{
    private const string ReturnPeriodYears = "returnPeriodYears";
    private const string AppliesEastOfLongitude = "appliesEastOfLongitude";

    public static readonly IReadOnlyList<Role> Kinds = [LandIntakeRoles.DesignStorm, LandIntakeRoles.RainfallTable, LandIntakeRoles.RainfallIntensity];

    public static readonly IReadOnlyList<Role> Relationships =
        [LandIntakeRoles.ForStorm, LandIntakeRoles.AppliesIn, LandIntakeRoles.PlaceNesting, PlatformRoles.Holding];

    // Null where no table applies in any place round the site.
    public static RainfallReading? Read(SnapshotDocument snapshot, Guid site, double longitude)
    {
        Guid? Only(Role role) => snapshot.Bound(role) is [var bound] ? bound.Id : null;
        IEnumerable<Guid> Along(Guid subject, Guid? predicate) => snapshot.Relationships
            .Where(edge => edge.SubjectId == subject && edge.PredicateId == predicate).Select(edge => edge.TargetId);

        var table = TableNearest(site, longitude, Only(LandIntakeRoles.PlaceNesting), Only(LandIntakeRoles.AppliesIn),
            RoleMembers.Of(snapshot, LandIntakeRoles.RainfallTable), Along);
        if (table is null) return null;

        var forStorm = Only(LandIntakeRoles.ForStorm);
        var intensities = RoleMembers.Of(snapshot, LandIntakeRoles.RainfallIntensity).ToDictionary(intensity => intensity.Id);
        var held = Along(table.Id, Only(PlatformRoles.Holding)).Select(id => intensities.GetValueOrDefault(id)).OfType<SnapshotThing>().ToList();
        var storms = new Dictionary<long, DesignStormRain>();
        foreach (var storm in RoleMembers.Of(snapshot, LandIntakeRoles.DesignStorm))
        {
            if (storm.StatedWholeNumber(ReturnPeriodYears) is not { } years || storm.StatedNumber("runoffCoefficientMultiplier") is not { } multiplier)
                continue;
            var rain = held
                .Where(intensity => Along(intensity.Id, forStorm).Contains(storm.Id))
                .Where(intensity => intensity.StatedNumber("durationMinutes") is not null && intensity.StatedNumber("millimetresPerHour") is not null)
                .Select(intensity => IntensityOf(intensity, intensity.StatedNumber("durationMinutes")!.Value, intensity.StatedNumber("millimetresPerHour")!.Value))
                .ToList();
            if (rain.Count > 0) storms[years] = new DesignStormRain(multiplier, new RainfallIntensities(rain));
        }
        return new RainfallReading(table.Id, storms);
    }

    // The table is read on the logarithms of its figures, which a figure not above 0 does not have.
    private static RainfallIntensity IntensityOf(SnapshotThing intensity, double durationMinutes, double millimetresPerHour) =>
        durationMinutes > 0 && millimetresPerHour > 0
            ? new RainfallIntensity(durationMinutes, millimetresPerHour)
            : throw new NodeFailedException(
                $"The rain intensity '{intensity.Name}' ({intensity.Id}) states {millimetresPerHour} mm/h over {durationMinutes} minutes; "
                + "both must be above 0, so the ground is not worked out until the model is corrected.");

    private static SnapshotThing? TableNearest(
        Guid site, double longitude, Guid? isIn, Guid? appliesIn, IReadOnlyList<SnapshotThing> tables, Func<Guid, Guid?, IEnumerable<Guid>> along)
    {
        foreach (var places in PlacesAround.NearestFirst(site, place => along(place, isIn)))
        {
            var applying = tables.Where(table => along(table.Id, appliesIn).Any(places.Contains)).ToList();
            if (applying.Count > 0)
                return applying
                    .Where(table => table.StatedNumber(AppliesEastOfLongitude) is { } east && east < longitude)
                    .MaxBy(table => table.StatedNumber(AppliesEastOfLongitude))
                    ?? applying.Where(table => table.StatedNumber(AppliesEastOfLongitude) is null).MinBy(table => table.Name, StringComparer.Ordinal);
        }
        return null;
    }
}
