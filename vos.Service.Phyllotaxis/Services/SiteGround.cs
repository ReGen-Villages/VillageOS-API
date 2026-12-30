using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Phyllotaxis.Services;

public sealed record SiteGround(TerrainGrid Grid, LocalFrame Frame, Border Border, double RadiusMetres)
{
    private const double SquareMetresPerHectare = 10_000;
    private const string GeometryProperty = "geometry";

    private sealed record SiteGrids(StoredGrid Heights, StoredGrid Slopes, StoredGrid Drainage, StoredGrid? RunoffClasses, StoredGrid? WaterDepths)
    {
        private readonly StoredGrid[] _held = [.. new[] { Heights, Slopes, Drainage, RunoffClasses, WaterDepths }.OfType<StoredGrid>()];

        public bool AreKnownAt(int cell) => _held.All(grid => double.IsFinite(grid.Values[cell]));
    }

    public static (SiteGround? Ground, IReadOnlyList<Role> StormWaterNotLookedAt) Of(
        PlacementReading reading, double waterDeeperThanMetres, double watercourseSetbackMetres, ILogger logger)
    {
        var heights = GridOf(reading.Site, "terrainHeightGrid");
        StoredGrid? OnTheSameCells(string property) =>
            heights is not null && GridOf(reading.Site, property) is { } grid && grid.LaidOutAs(heights) ? grid : null;

        var slopes = OnTheSameCells("terrainSlopeGrid");
        var drainage = OnTheSameCells("drainageAreaGrid");
        var runoffClasses = OnTheSameCells("runoffClassOneInHundredBuiltOverGrid");
        var waterDepths = OnTheSameCells("standingWaterOneInHundredBuiltOverGrid");

        List<Role> stormWaterNotLookedAt = [];
        if (runoffClasses is null) stormWaterNotLookedAt.Add(PhyllotaxisRoles.FlowingStormWater);
        if (waterDepths is null) stormWaterNotLookedAt.Add(PhyllotaxisRoles.StandingStormWater);
        if (reading.Border is not { } border || heights is null || slopes is null || drainage is null) return (null, stormWaterNotLookedAt);

        var frame = LocalFrame.Of(heights);
        var layers = LayersOf(reading.LayerFeaturesKeptOff, frame, logger);
        var reachOfALine = watercourseSetbackMetres + heights.CellSizeMetres / 2;
        bool Floods(int cell) =>
            runoffClasses is not null && reading.RunoffCodesKeptOff.Contains(runoffClasses.Values[cell])
            || waterDepths is not null && waterDepths.Values[cell] > waterDeeperThanMetres;
        Ground GroundAt(int cell, PlanePoint centre) =>
            layers.Any(layer => Covers(layer, centre, reachOfALine)) ? Ground.ProtectedZone
            : Floods(cell) ? Ground.Floods
            : Ground.Buildable;

        var ground = Laid(new SiteGrids(heights, slopes, drainage, runoffClasses, waterDepths), frame, [.. border.Select(frame.At)], GroundAt);
        return (ground, stormWaterNotLookedAt);
    }

    private static SiteGround? Laid(SiteGrids grids, LocalFrame frame, IReadOnlyList<PlanePoint> corners, Func<int, PlanePoint, Ground> groundAt)
    {
        var (columns, rows, cellMetres) = (grids.Heights.Columns, grids.Heights.Rows, grids.Heights.CellSizeMetres);
        var border = new Border([.. corners.Select(corner => new Point(corner.X, corner.Y))]);
        PlanePoint CentreOf(int cell) => new(cell % columns * cellMetres, cell / columns * cellMetres);
        bool IsInside(int cell) => grids.AreKnownAt(cell) && border.Holds(new Point(CentreOf(cell).X, CentreOf(cell).Y));

        var inside = Enumerable.Range(0, columns * rows).Select(IsInside).ToList();
        if (!inside.Contains(true)) return null;

        var hectaresPerCell = cellMetres * cellMetres / SquareMetresPerHectare;
        var terrain = new TerrainGrid(
            columns, rows, cellMetres, grids.Heights.Values, grids.Slopes.Values,
            [.. grids.Drainage.Values.Select(hectares => hectares / hectaresPerCell)], inside,
            [.. inside.Select((isInside, cell) => isInside ? groundAt(cell, CentreOf(cell)) : Ground.Buildable)]);
        return new SiteGround(terrain, frame, border, CircleRadius.OfArea(new PlaneShape([new PlanePolygon(corners, [])]).AreaSquareMetres));
    }

    private static StoredGrid? GridOf(SnapshotThing? site, string property) =>
        site is not null && StoredGrid.Read(site, property) is { CellSizeMetres: > 0, Rows: > 0, Columns: > 0 } grid && grid.LaidOutAs(grid) ? grid : null;

    private static List<LayerGeometry> LayersOf(IReadOnlyList<SnapshotThing> features, LocalFrame frame, ILogger logger)
    {
        List<LayerGeometry> layers = [];
        foreach (var feature in features)
            if (feature.StatedValue(GeometryProperty) is { } stated && LayerGeometry.Read(stated.Value, frame) is { } layer)
                layers.Add(layer);
            else
                logger.LogWarning("Site layer feature {Feature} holds no area or line Phyllotaxis can read, so no ground is kept clear for it.", feature.Id);
        return layers;
    }

    private static bool Covers(LayerGeometry layer, PlanePoint point, double reachOfALine) => layer switch
    {
        LayerShape { Shape: var shape } => shape.Encloses(point),
        LayerLines { Lines: var lines } => lines.Any(line => line.DistanceMetres(point) <= reachOfALine),
        _ => false,
    };
}
