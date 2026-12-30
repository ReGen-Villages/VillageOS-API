using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public readonly record struct GroundRound(PlanePoint Middle, double InnerRadiusMetres, double OuterRadiusMetres);

public static class SensorPlaces
{
    private const double TurnToTheNextRadians = 2.399963229728653;
    private const int MostPlacesTriedForEach = 32;

    // Along the streets, from the village's middle outwards, each at least the spacing away from the others.
    public static IReadOnlyList<PlanePoint> AlongTheStreets(IReadOnlyList<Street> streets, PlanePoint villageMiddle, double spacingMetres)
    {
        List<PlanePoint> taken = [];
        foreach (var node in StreetNetwork.Of(streets, []).Nodes.OrderBy(node => StreetLine.Distance(node, villageMiddle)))
            if (taken.All(other => StreetLine.Distance(other, node) >= spacingMetres))
                taken.Add(node);
        return taken;
    }

    // The turn between two places keeps them evenly apart at any count. Fewer come back where too little of the ground is free.
    public static IReadOnlyList<PlanePoint> SpreadOver(GroundRound ground, int count, Func<PlanePoint, bool> isFree)
    {
        var (inner, outer) = (ground.InnerRadiusMetres * ground.InnerRadiusMetres, ground.OuterRadiusMetres * ground.OuterRadiusMetres);
        List<PlanePoint> found = [];
        for (var tried = 1; tried <= MostPlacesTriedForEach && found.Count < count; tried *= 2)
        {
            found.Clear();
            for (var place = 0; place < count * tried && found.Count < count; place++)
            {
                var radius = Math.Sqrt(inner + (outer - inner) * (place + 0.5) / (count * tried));
                var (y, x) = Math.SinCos(place * TurnToTheNextRadians);
                var point = new PlanePoint(ground.Middle.X + radius * x, ground.Middle.Y + radius * y);
                if (isFree(point)) found.Add(point);
            }
        }

        return found;
    }
}
