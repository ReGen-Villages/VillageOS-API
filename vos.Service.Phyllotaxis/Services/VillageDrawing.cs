using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public sealed record DrawnLayout(IReadOnlyList<DrawnThing> Things, int OverlappingPlots, double LandSquareMetres);

public sealed record VillageDrawing(DrawnLayout? Layout, IReadOnlyList<Role> FoundNoPlaceBecause)
{
    public static VillageDrawing None(params IReadOnlyList<Role> because) => new(null, because);

    public static VillageDrawing Of(
        SiteGround ground, PlaceOnTheGround core, double builtRadiusMetres, VillageRequest request, StreetLayout streetLayout, double? windFromDegrees,
        VillageAssumptions assumptions)
    {
        var entrances = request.Wanted.Entrances;
        var site = new VillageSite(
            ground.Grid, ground.Border, core.Centre, builtRadiusMetres, core.SlopePercent, entrances.Count > 0 ? entrances[0] : null, windFromDegrees);
        var streets = StreetLayouts.FrameFor(streetLayout, site, assumptions.Streets);
        var village = VillageLayout.Draw(new VillageGround(streets.Frame, ground.Border, ground.Grid), request.Wanted, assumptions.Layout);

        List<Role> because = [];
        if (village.HomesMissing.Count > 0) because.Add(PhyllotaxisRoles.HomesDoNotFit);
        if (village.ServicesNotPlaced.Count > 0) because.Add(PhyllotaxisRoles.ServicesDoNotFit);
        if (entrances.Count == 0) because.Add(PhyllotaxisRoles.EntrancesNotKnown);
        if (AreTooClose(entrances, ground.Border, assumptions.LeastShareOfTheDiagonalBetweenEntrances)) because.Add(PhyllotaxisRoles.EntrancesTooClose);
        if (village.EntrancesNotJoined.Count > 0) because.Add(PhyllotaxisRoles.EntranceWithoutAWay);
        if (village.BlocksNotJoined.Count > 0) because.Add(PhyllotaxisRoles.BlockWithoutAWay);
        if (streets.TooFlatToFollowTheGround) because.Add(PhyllotaxisRoles.GroundTooFlatForContourStreets);

        return new VillageDrawing(
            new DrawnLayout(
                DrawnThings.Of(village, ground.Frame, request.Elements),
                PlotOverlaps.Count([.. village.Homes.Select(home => home.OnTheGround), .. village.Services.Select(service => service.OnTheGround)]),
                VillageLand.SquareMetresOf(village)),
            because);
    }

    private static bool AreTooClose(IReadOnlyList<Point> entrances, Border border, double leastShareOfTheDiagonal) =>
        entrances.Count > 1 && LongestDistanceAmong(entrances) < leastShareOfTheDiagonal * LongestDistanceAmong(border.Corners);

    private static double LongestDistanceAmong(IReadOnlyList<Point> points) => points.Max(one => points.Max(one.DistanceTo));
}
