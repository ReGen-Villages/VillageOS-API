using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Geometry;

namespace vos.Service.Phyllotaxis.Services;

public static class VillageLand
{
    // Measured from the joined outlines, because a street inside a block lies on land that the block counts too.
    public static double SquareMetresOf(DrawnVillage village) => new PlaneShape(
        [
            .. village.Blocks.Select(block => Outline(block.Outline)),
            .. village.Streets.SelectMany(street => street.Pieces).Select(piece => Outline(piece.Corners)),
            .. village.Services.Select(service => Outline(service.OnTheGround.Corners)),
            .. (village.Facilities?.OnUrbanLand ?? []).Select(plot => Outline(plot.Corners)),
        ]).AreaSquareMetres;

    private static PlanePolygon Outline(IReadOnlyList<Point> corners) => new([.. corners.Select(corner => new PlanePoint(corner.East, corner.North))], []);
}
