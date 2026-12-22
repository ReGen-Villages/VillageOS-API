using System.Text.Json;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

public sealed record HeldElevation(string? Boundary, IReadOnlyList<string> FiguresStated, IReadOnlyList<string> StampsStated)
{
    // The explore page posts the whole submission again whenever a dial settles, and the elevation service's
    // free tier allows few calls a day across the platform, so a border is looked up once rather than on every save.
    public bool NeedsLookupFor(IReadOnlyList<BoundaryPoint> postedBorder) =>
        BorderMovedFrom(postedBorder) || FiguresStated.Count < SiteElevationReader.Figures.Count;

    public bool BorderMovedFrom(IReadOnlyList<BoundaryPoint> postedBorder) =>
        Boundary != BoundaryGeometry.ToGeoJson(postedBorder);
}

public static class SiteElevationReader
{
    public const string CentreFigure = "elevationMetres";
    public const string LowestFigure = "elevationMinimumMetres";
    public const string HighestFigure = "elevationMaximumMetres";

    public static readonly IReadOnlyList<string> Figures = [CentreFigure, LowestFigure, HighestFigure];

    public static IReadOnlyList<string> FiguresIn(AnsweredElevation? answered) =>
    [
        .. answered?.ElevationMetres is null ? [] : new[] { CentreFigure },
        .. answered?.Range is null ? [] : new[] { LowestFigure, HighestFigure },
    ];

    public const string BoundaryProperty = "boundary";
    public const string GroundWorkedOutStamp = "groundWorkedOutAt";
    public const string ClimateWorkedOutStamp = "climateWorkedOutAt";

    private static readonly IReadOnlyList<string> StampsOfWorkAtTheBorder = [GroundWorkedOutStamp, ClimateWorkedOutStamp];

    public static SubscriptionSelector Selector(Guid siteId, Guid parcelId, Guid studyId) => new()
    {
        Ids = [siteId, parcelId, studyId],
        IncludeIsAncestors = false,
        IncludeRelationships = false,
    };

    public static HeldElevation Read(SnapshotDocument snapshot, Guid siteId, Guid parcelId, Guid studyId)
    {
        var site = snapshot.Things.FirstOrDefault(thing => thing.Id == siteId);
        var parcel = snapshot.Things.FirstOrDefault(thing => thing.Id == parcelId);

        var boundary = parcel?.StatedValue(BoundaryProperty) is { Value.ValueKind: JsonValueKind.String } stated
            ? stated.Value.GetString()
            : null;
        IReadOnlyList<string> figures = site is null
            ? []
            : [.. Figures.Where(name => site.StatedValue(name) is { Value.ValueKind: not JsonValueKind.Null })];
        var study = snapshot.Things.FirstOrDefault(thing => thing.Id == studyId);
        return new HeldElevation(boundary, figures, [.. StampsOfWorkAtTheBorder.Where(stamp => States(study, stamp))]);
    }

    public static bool StatesTheGroundWorkedOut(SnapshotThing? study) => States(study, GroundWorkedOutStamp);

    private static bool States(SnapshotThing? study, string stamp) =>
        study?.StatedValue(stamp) is { Value.ValueKind: not JsonValueKind.Null };

    public static SubscriptionSelector StudySelector(Guid studyId) => new()
    {
        Ids = [studyId],
        IncludeIsAncestors = false,
        IncludeRelationships = false,
    };
}
