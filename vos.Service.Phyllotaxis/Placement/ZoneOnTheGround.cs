using vos.Service.Shared.Geometry;

namespace vos.Service.Phyllotaxis.Placement;

public enum LandUse
{
    Homes,
    Services,
    Parks,
    TechnicalFacilities,
    FoodProduction,
    Reservoirs,
    WindTurbines,
}

// A distance nobody has typed in is 0, and the page says that it is not known.
public sealed record ZoneOnTheGround(
    PlaneShape Shape, IReadOnlySet<LandUse> UsesNotAllowed, double LeastToTheBorderMetres, double LeastToAStreetMetres)
{
    private const double RoundingMetres = 1e-6;

    public bool Holds(Point point) => Shape.Encloses(new PlanePoint(point.East, point.North));

    public bool Allows(Point point, LandUse use, Border border)
    {
        var isNotAllowed = UsesNotAllowed.Contains(use);
        var leastToTheBorder = use == LandUse.Parks ? 0 : LeastToTheBorderMetres;
        return !isNotAllowed && leastToTheBorder <= 0
            || !Holds(point)
            || !isNotAllowed && border.DistanceToTheEdge(point) >= leastToTheBorder - RoundingMetres;
    }
}
