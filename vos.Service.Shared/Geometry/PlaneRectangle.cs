namespace vos.Service.Shared.Geometry;

// The width runs along the bearing and the depth to its right.
public sealed record PlaneRectangle(PlanePoint Middle, double WidthMetres, double DepthMetres, double BearingDegrees)
{
    public IReadOnlyList<PlanePoint> Corners => [At(-0.5, -0.5), At(0.5, -0.5), At(0.5, 0.5), At(-0.5, 0.5)];

    public double AreaSquareMetres => WidthMetres * DepthMetres;

    public bool Encloses(PlanePoint point, double marginMetres)
    {
        var (sin, cos) = Math.SinCos(double.DegreesToRadians(BearingDegrees));
        var (x, y) = (point.X - Middle.X, point.Y - Middle.Y);
        return Math.Abs(x * sin + y * cos) <= WidthMetres / 2 + marginMetres && Math.Abs(x * cos - y * sin) <= DepthMetres / 2 + marginMetres;
    }

    // In the same middle and proportions, and never larger than this one.
    public PlaneRectangle ShrunkTo(double areaSquareMetres)
    {
        var share = Math.Sqrt(Math.Min(1, areaSquareMetres / AreaSquareMetres));
        return this with { WidthMetres = WidthMetres * share, DepthMetres = DepthMetres * share };
    }

    private PlanePoint At(double shareOfWidth, double shareOfDepth)
    {
        var (sin, cos) = Math.SinCos(double.DegreesToRadians(BearingDegrees));
        var (along, across) = (shareOfWidth * WidthMetres, shareOfDepth * DepthMetres);
        return new(Middle.X + along * sin + across * cos, Middle.Y + along * cos - across * sin);
    }
}
