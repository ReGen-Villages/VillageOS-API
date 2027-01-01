using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.Geometry;

// The ground the storm of 1 in 100 years covers when all of the site is built over, by the cells of the site's height grid.
public sealed class StormWater(SnapshotThing site, StoredGrid heights, IReadOnlySet<double> runoffCodesOfWater, double waterDeeperThanMetres)
{
    private readonly StoredGrid? _runoffClasses = heights.OnTheSameCells(site, "runoffClassOneInHundredBuiltOverGrid");
    private readonly StoredGrid? _waterDepths = heights.OnTheSameCells(site, "standingWaterOneInHundredBuiltOverGrid");

    public bool KnowsWhereWaterFlows => _runoffClasses is not null;

    public bool KnowsWhereWaterStands => _waterDepths is not null;

    public bool Covers(int cell) =>
        _runoffClasses is not null && runoffCodesOfWater.Contains(_runoffClasses.Values[cell])
        || _waterDepths is not null && _waterDepths.Values[cell] > waterDeeperThanMetres;

    // A grid the site does not hold leaves no gap.
    public bool HasNoGapAt(int cell) =>
        (_runoffClasses is null || double.IsFinite(_runoffClasses.Values[cell])) && (_waterDepths is null || double.IsFinite(_waterDepths.Values[cell]));
}
