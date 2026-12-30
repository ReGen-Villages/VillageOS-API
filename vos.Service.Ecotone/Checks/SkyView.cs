using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public sealed record Building(IReadOnlyList<PlanePoint> Corners, double HeightMetres);

public static class SkyView
{
    private const double MetresBetweenPlaces = 25;
    private const double FarthestBuildingMetres = 100;
    private const int Directions = 36;

    // The mean over the streets' length, seen from the ground in the middle of the street. In a street lined without a gap it is the canyon formula's own share.
    public static double? ShareSeenFromTheStreets(IReadOnlyList<Street> streets, IReadOnlyList<Building> buildings)
    {
        var (seen, metres) = (0d, 0d);
        foreach (var line in streets.Select(street => new StreetLine(street)).Where(line => line.LengthMetres > 0))
        {
            var places = (int)Math.Ceiling(line.LengthMetres / MetresBetweenPlaces);
            for (var place = 0; place < places; place++)
                seen += ShareSeenFrom(line.PointAt(line.LengthMetres * (place + 0.5) / places), buildings) * line.LengthMetres / places;
            metres += line.LengthMetres;
        }

        return metres > 0 ? seen / metres : null;
    }

    private static double ShareSeenFrom(PlanePoint place, IReadOnlyList<Building> buildings)
    {
        var near = buildings.Where(building => EdgesOf(building).Any(edge => DistanceTo(edge, place) <= FarthestBuildingMetres)).ToList();
        return Enumerable.Range(0, Directions).Average(direction =>
        {
            var (y, x) = Math.SinCos(2 * Math.PI * (direction + 0.5) / Directions);
            var steepest = near.Select(building => building.HeightMetres / MetresToThe(building, place, x, y)).DefaultIfEmpty(0).Max();
            return 1 / (1 + steepest * steepest);
        });
    }

    private static double MetresToThe(Building building, PlanePoint place, double x, double y) =>
        EdgesOf(building).Select(edge => MetresToThe(edge, place, x, y)).Min();

    private static double MetresToThe((PlanePoint From, PlanePoint To) edge, PlanePoint place, double x, double y)
    {
        var (alongX, alongY) = (edge.To.X - edge.From.X, edge.To.Y - edge.From.Y);
        var (fromX, fromY) = (edge.From.X - place.X, edge.From.Y - place.Y);
        var cross = x * alongY - y * alongX;
        if (cross == 0) return double.PositiveInfinity;
        var metres = (fromX * alongY - fromY * alongX) / cross;
        var share = (fromX * y - fromY * x) / cross;
        return metres > 0 && share is >= 0 and <= 1 ? metres : double.PositiveInfinity;
    }

    private static double DistanceTo((PlanePoint From, PlanePoint To) edge, PlanePoint place) =>
        new PlaneLine([edge.From, edge.To]).DistanceMetres(place);

    private static IEnumerable<(PlanePoint From, PlanePoint To)> EdgesOf(Building building) =>
        building.Corners.Select((corner, index) => (corner, building.Corners[(index + 1) % building.Corners.Count]));
}
