namespace vos.Service.Phyllotaxis.Placement;

// From its corner with the lowest measures, in the straight grid of streets.
public readonly record struct StreetRectangle(double Along, double Across, double LengthAlong, double LengthAcross)
{
    public StreetPoint Middle => new(Along + LengthAlong / 2, Across + LengthAcross / 2);

    public double EndAlong => Along + LengthAlong;
    public double EndAcross => Across + LengthAcross;
}

public sealed record VillageGround(StreetFrame Frame, Border Border, TerrainGrid Grid)
{
    private const double MostMetresBetweenSamples = 10;

    public GroundRectangle OnTheGround(StreetRectangle rectangle) =>
        new(Frame.ToGround(rectangle.Middle), rectangle.LengthAlong, rectangle.LengthAcross, Frame.BearingAt(rectangle.Middle));

    public bool Allows(GroundRectangle rectangle)
    {
        var alongWidth = Shares(rectangle.WidthMetres);
        var alongDepth = Shares(rectangle.DepthMetres);
        return alongWidth.All(width => alongDepth.All(depth => Allows(rectangle.At(width, depth))));
    }

    public bool Allows(Point point) => Border.Holds(point) && !Grid.IsKeptClear(point);

    private IReadOnlyList<double> Shares(double lengthMetres)
    {
        var pieces = Math.Max(1, (int)Math.Ceiling(lengthMetres / Math.Min(MostMetresBetweenSamples, Grid.CellMetres)));
        return [.. Enumerable.Range(0, pieces + 1).Select(piece => (double)piece / pieces - 0.5)];
    }
}
