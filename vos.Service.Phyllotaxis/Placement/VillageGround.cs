namespace vos.Service.Phyllotaxis.Placement;

// From its corner with the lowest measures, in the straight grid of streets.
public readonly record struct StreetRectangle(double Along, double Across, double LengthAlong, double LengthAcross)
{
    private const double RoundingMetres = 1e-6;

    public StreetPoint Middle => new(Along + LengthAlong / 2, Across + LengthAcross / 2);

    public double EndAlong => Along + LengthAlong;
    public double EndAcross => Across + LengthAcross;

    public double SquareMetres => LengthAlong * LengthAcross;

    public bool Holds(StreetRectangle other) =>
        other.Along >= Along - RoundingMetres && other.EndAlong <= EndAlong + RoundingMetres
        && other.Across >= Across - RoundingMetres && other.EndAcross <= EndAcross + RoundingMetres;

    public bool Overlaps(StreetRectangle other) =>
        Along < other.EndAlong - RoundingMetres && other.Along < EndAlong - RoundingMetres
        && Across < other.EndAcross - RoundingMetres && other.Across < EndAcross - RoundingMetres;

    public double OverlapSquareMetres(StreetRectangle other) =>
        Math.Max(0, Math.Min(EndAlong, other.EndAlong) - Math.Max(Along, other.Along))
        * Math.Max(0, Math.Min(EndAcross, other.EndAcross) - Math.Max(Across, other.Across));
}

public sealed record VillageGround(StreetFrame Frame, Border Border, TerrainGrid Grid)
{
    private const double MostMetresBetweenSamples = 10;

    // Each with the distance the built land keeps from it.
    public IReadOnlyList<KeepClear> Reservoirs { get; init; } = [];

    public IReadOnlyList<ZoneOnTheGround> Zones { get; init; } = [];

    public GroundRectangle OnTheGround(StreetRectangle rectangle) =>
        new(Frame.ToGround(rectangle.Middle), rectangle.LengthAlong, rectangle.LengthAcross, Frame.BearingAt(rectangle.Middle));

    public bool Allows(GroundRectangle plot, LandUse use, bool mayFlood = false) => Allows(plot, mayFlood) && ZonesAllow(plot, use);

    // Without a use, because a street may cross every zone.
    public bool Allows(GroundRectangle rectangle, bool mayFlood = false) =>
        !ReachesAReservoir(rectangle) && SamplesOf(rectangle).All(point => Allows(point, mayFlood));

    public bool ZonesAllow(GroundRectangle plot, LandUse use) =>
        Zones.Count == 0 || SamplesOf(plot).All(point => Zones.All(zone => zone.Allows(point, use, Border)));

    public bool ZonesAllowAReservoir(Point centre, double radiusMetres) =>
        ZonesAllow(new GroundRectangle(centre, 2 * radiusMetres, 2 * radiusMetres, 0), LandUse.Reservoirs);

    public bool AZoneForbids(Point point, LandUse use) => Zones.Any(zone => zone.UsesNotAllowed.Contains(use) && zone.Holds(point));

    public double LeastToAStreetMetresAt(GroundRectangle plot) =>
        Zones.Where(zone => zone.LeastToAStreetMetres > 0 && SamplesOf(plot).Any(zone.Holds)).Select(zone => zone.LeastToAStreetMetres).DefaultIfEmpty(0).Max();

    public bool Allows(Point point, bool mayFlood = false) =>
        Border.Holds(point) && !IsAtAReservoir(point) && (!Grid.IsKeptClear(point) || mayFlood && Grid.GroundAt(point) == Ground.Floods);

    public bool IsKeptClear(Point point) => Grid.IsKeptClear(point) || IsAtAReservoir(point);

    public bool ReachesAReservoir(GroundRectangle rectangle) => Reservoirs.Any(reservoir => rectangle.DistanceTo(reservoir.Centre) < reservoir.RadiusMetres);

    private bool IsAtAReservoir(Point point) => Reservoirs.Any(reservoir => reservoir.Centre.DistanceTo(point) < reservoir.RadiusMetres);

    private IEnumerable<Point> SamplesOf(GroundRectangle rectangle)
    {
        var alongDepth = Shares(rectangle.DepthMetres);
        return Shares(rectangle.WidthMetres).SelectMany(width => alongDepth.Select(depth => rectangle.At(width, depth)));
    }

    private IReadOnlyList<double> Shares(double lengthMetres)
    {
        var pieces = Math.Max(1, (int)Math.Ceiling(lengthMetres / Math.Min(MostMetresBetweenSamples, Grid.CellMetres)));
        return [.. Enumerable.Range(0, pieces + 1).Select(piece => (double)piece / pieces - 0.5)];
    }
}
