using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Phyllotaxis.Services;

public sealed record SiteGround(TerrainGrid Grid, LocalFrame Frame, Border Border, double RadiusMetres)
{
    // Those that cover ground inside the border.
    public IReadOnlyList<ZoneOnTheGround> Zones { get; init; } = [];

    public VillageGround Under(StreetFrame frame) => new(frame, Border, Grid) { Zones = Zones };

    public bool AZoneLimits(LandUse use) => Zones.Any(zone => zone.Limits(use));

    private const double SquareMetresPerHectare = 10_000;
    private const double LeastOverlapSquareMetres = 1;
    private const string GeometryProperty = "geometry";

    private sealed record SiteGrids(StoredGrid Heights, StoredGrid Slopes, StoredGrid Drainage, StormWater Storm)
    {
        public bool AreKnownAt(int cell) =>
            double.IsFinite(Heights.Values[cell]) && double.IsFinite(Slopes.Values[cell]) && double.IsFinite(Drainage.Values[cell]) && Storm.HasNoGapAt(cell);
    }

    public static (SiteGround? Ground, IReadOnlyList<Role> NotLookedAt) Of(
        PlacementReading reading, double waterDeeperThanMetres, double watercourseSetbackMetres, ILogger logger)
    {
        if (reading.Model.Site is not { } site || StoredGrid.HeightsOf(site) is not { } heights)
            return (null, [PhyllotaxisRoles.FlowingStormWater, PhyllotaxisRoles.StandingStormWater]);

        var storm = new StormWater(site, heights, reading.RunoffCodesKeptOff, waterDeeperThanMetres);
        List<Role> notLookedAt = [];
        if (!storm.KnowsWhereWaterFlows) notLookedAt.Add(PhyllotaxisRoles.FlowingStormWater);
        if (!storm.KnowsWhereWaterStands) notLookedAt.Add(PhyllotaxisRoles.StandingStormWater);
        if (reading.Border is not { } border || heights.OnTheSameCells(site, "terrainSlopeGrid") is not { } slopes
            || heights.OnTheSameCells(site, "drainageAreaGrid") is not { } drainage) return (null, notLookedAt);

        var frame = LocalFrame.Of(heights);
        var layers = reading.LayerFeaturesKeptOff.Select(feature => LayerOf(feature, frame, logger)).OfType<LayerGeometry>().ToList();
        var zones = ZonesOf(reading.Zones, frame, logger);
        if (layers.Count < reading.LayerFeaturesKeptOff.Count || zones.Count < reading.Zones.Count) notLookedAt.Add(PhyllotaxisRoles.SharedShapeNotRead);
        var reachOfALine = watercourseSetbackMetres + heights.CellSizeMetres / 2;
        Ground GroundAt(int cell, PlanePoint centre) =>
            layers.Any(layer => Covers(layer, centre, reachOfALine)) ? Ground.ProtectedZone
            : storm.Covers(cell) ? Ground.Floods
            : Ground.Buildable;

        var ground = Laid(new SiteGrids(heights, slopes, drainage, storm), frame, [.. border.Select(frame.At)], GroundAt);
        return (ground?.WithTheZonesInside(zones), notLookedAt);
    }

    private SiteGround WithTheZonesInside(IReadOnlyList<ZoneOnTheGround> zones)
    {
        var inside = new PlaneShape([new PlanePolygon([.. Border.Corners.Select(corner => new PlanePoint(corner.East, corner.North))], [])]);
        return this with { Zones = [.. zones.Where(zone => zone.Shape.OverlapSquareMetres(inside) > LeastOverlapSquareMetres)] };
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

    private static List<ZoneOnTheGround> ZonesOf(IReadOnlyList<HeldZone> held, LocalFrame frame, ILogger logger)
    {
        List<ZoneOnTheGround> zones = [];
        foreach (var zone in held)
            if (LayerOf(zone.Feature, frame, logger)?.Shape is { } shape)
                zones.Add(new(shape, zone.UsesNotAllowed, zone.LeastToTheBorderMetres, zone.LeastToAStreetMetres));
        return zones;
    }

    private static LayerGeometry? LayerOf(SnapshotThing feature, LocalFrame frame, ILogger logger)
    {
        if (feature.StatedValue(GeometryProperty) is { } stated && LayerGeometry.Read(stated.Value, frame) is { } layer) return layer;
        logger.LogWarning("Site layer feature {Feature} holds no area or line Phyllotaxis can read, so the places do not take account of it.", feature.Id);
        return null;
    }

    private static bool Covers(LayerGeometry layer, PlanePoint point, double reachOfALine) =>
        layer.Shape is { } shape && shape.Encloses(point) || layer.Lines.Any(line => line.DistanceMetres(point) <= reachOfALine);
}
