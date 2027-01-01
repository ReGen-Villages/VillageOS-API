using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Watershed.Terrain;

namespace vos.Service.Watershed.Services;

// The model adds up the land of the drawn village that drains to the basin, so no plot or street is read here.
public sealed class StormBasinReading
{
    public static readonly Role UsesRainfallTable = new("usesRainfallTable", RoleIdentity.Of("usesRainfallTable"));

    private static readonly IReadOnlyList<Role> Roles =
        [LandIntakeRoles.Parcel, .. RainfallReading.Kinds, .. RainfallReading.Relationships, UsesRainfallTable];

    private readonly StudyReading _model;
    private readonly RainfallReading? _rainfall;
    private readonly StormBasin? _basin;

    private StormBasinReading(SnapshotDocument snapshot, StudyReading model, StudyInputs study)
    {
        _model = model;
        if (!VillageIsDrawn || model.Site is not { } site
            || model.HeldBy(site, LandIntakeRoles.Parcel).Select(ParcelBorder.Read).FirstOrDefault(corners => corners is not null) is not { } border) return;

        _rainfall = RainfallReading.Read(snapshot, site.Id, border.Average(corner => corner.Longitude));
        if (study.NumberIfKnown("stormReturnPeriodYears") is not { } years || _rainfall?.StormsByReturnPeriodYears.GetValueOrDefault((long)years) is not { } storm
            || GroundReading.RunoffInputsOf(study.NumberIfKnown) is not { } runoff
            || study.NumberIfKnown("landDrainingToTheStormBasinSquareMetres") is not { } drained
            || study.NumberIfKnown("roofAndPavingDrainingToTheStormBasinSquareMetres") is not { } roofAndPaving) return;

        _basin = StormBasin.Of(
            new(roofAndPaving, drained - roofAndPaving, study.Number("groundSlopeAboveTheVillagePercent") / 100), runoff,
            new(
                study.Number("openGroundFlowPathPerSideOfTheLand"), study.Number("stormStorageOversizeFactor"),
                study.NumberIfKnown("statedLargestStormOutflowCubicMetresPerSecond")),
            storm);
    }

    private bool VillageIsDrawn => _model.Study.StatedInstant("layoutWorkedOutAt") is not null;

    public static SubscriptionSelector Selector(Guid studyId) =>
        StudyReading.Selector(studyId, Roles, [.. RainfallReading.Relationships, UsesRainfallTable], [], [], RainfallReading.Kinds);

    public static StormBasinReading Of(SnapshotDocument snapshot, Guid studyId, StudyInputs study) =>
        new(snapshot, StudyReading.Of(snapshot, studyId, Roles, "the storm water basin"), study);

    // Without a village every figure and the time are taken back.
    public object Written(ModelTimeReading modelNow)
    {
        var fragment = new StudyFragment(_model);
        fragment.State("stormBasinWorkedOutAt", WrittenValue.Instant(VillageIsDrawn ? modelNow.Now.UtcDateTime : null));
        fragment.State("stormWaterStorageNeededCubicMetres", WrittenValue.Decimal(_basin?.StorageCubicMetres));
        fragment.State("stormLengthDecidingTheStorageMinutes", WrittenValue.Decimal(_basin?.DecidingStormMinutes));
        fragment.State("openGroundStormOutflowCubicMetresPerSecond", WrittenValue.Decimal(_basin?.OpenGroundOutflowCubicMetresPerSecond));
        fragment.RelateOnlyTo(_model.Study.Id, UsesRainfallTable, _rainfall is { } rainfall ? [rainfall.Table] : []);
        return fragment.Written("storm water basin worked out");
    }
}
