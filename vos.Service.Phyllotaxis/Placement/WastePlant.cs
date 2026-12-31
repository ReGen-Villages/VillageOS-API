namespace vos.Service.Phyllotaxis.Placement;

public static class WastePlant
{
    public static Point Downwind(
        Point village,
        double builtRadiusMetres,
        double greenhouseRadiusMetres,
        double bufferMetres,
        double windFromDegrees,
        WastePlantAssumptions assumptions)
    {
        var distance = Math.Max(builtRadiusMetres + bufferMetres, greenhouseRadiusMetres + assumptions.ClearOfGreenhousesMetres);
        var bearing = (windFromDegrees + 180 + assumptions.BearingFromDownwindDegrees) * Math.PI / 180;
        return new Point(village.East + distance * Math.Sin(bearing), village.North + distance * Math.Cos(bearing));
    }
}
