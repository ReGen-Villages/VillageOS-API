using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public sealed record DrawnLayout(
    IReadOnlyList<DrawnThing> Things, IReadOnlyList<GroundRectangle> PlotsLivedOn, IReadOnlyList<GroundRectangle> Workplaces,
    IReadOnlyList<GroundRectangle> PlotsAndStreets, int OverlappingPlots, double LandSquareMetres);

public sealed record VillageDrawing(DrawnLayout? Layout, IReadOnlyList<Role> FoundNoPlaceBecause, IReadOnlyList<FacilityPlot> FoundNoPlotFor)
{
    public IReadOnlyList<ReservoirPlace>? ReservoirsAfterTheVillage { get; init; }

    public static VillageDrawing None(params IReadOnlyList<Role> because) => new(null, because, []);

    public static VillageDrawing Of(
        SiteGround ground, IReadOnlyList<KeepClear> reservoirs, PlaceOnTheGround core, double builtRadiusMetres, VillageRequest request,
        FacilityRequest facilities, StreetLayout streetLayout, double? windFromDegrees, VillageAssumptions assumptions)
    {
        var entrances = request.Wanted.Entrances;
        var site = new VillageSite(
            ground.Grid, ground.Border, core.Centre, builtRadiusMetres, core.SlopePercent, entrances.Count > 0 ? entrances[0] : null, windFromDegrees);
        var streets = StreetLayouts.FrameFor(streetLayout, site, assumptions.Streets);
        var village = VillageLayout.Draw(
            ground.Under(streets.Frame) with { Reservoirs = reservoirs }, request.Wanted with { Facilities = facilities.Wanted }, assumptions.Layout);
        var drawn = village.Facilities!;

        List<Role> because = [];
        if (village.HomesMissing.Count > 0) because.Add(PhyllotaxisRoles.HomesDoNotFit);
        if (village.ServicesNotPlaced.Count > 0) because.Add(PhyllotaxisRoles.ServicesDoNotFit);
        if (entrances.Count == 0) because.Add(PhyllotaxisRoles.EntrancesNotKnown);
        if (AreTooClose(entrances, ground.Border, assumptions.LeastShareOfTheDiagonalBetweenEntrances)) because.Add(PhyllotaxisRoles.EntrancesTooClose);
        if (village.EntrancesNotJoined.Count > 0) because.Add(PhyllotaxisRoles.EntranceWithoutAWay);
        if (village.BlocksNotJoined.Count > 0) because.Add(PhyllotaxisRoles.BlockWithoutAWay);
        if (streets.TooFlatToFollowTheGround) because.Add(PhyllotaxisRoles.GroundTooFlatForContourStreets);
        if (facilities.NoEntranceHasAHub) because.Add(PhyllotaxisRoles.NoEntranceWithAMobilityHub);
        if (drawn.Hubs.EntrancesWithoutRoom.Any(position => !village.EntrancesNotJoined.Contains(entrances[(int)position])))
            because.Add(PhyllotaxisRoles.MobilityHubDoesNotFit);
        because.AddRange(drawn.Technical.NotPlaced.Select(missing => ReasonFor(missing.Because)).Distinct());
        if (drawn.FoodBuildings.NotPlaced.Count > 0) because.Add(PhyllotaxisRoles.FoodBuildingDoesNotFit);
        if (drawn.Greenhouses.NotPlaced.Count > 0) because.Add(PhyllotaxisRoles.GreenhousesDoNotFit);

        if (UsesWithoutRoom(village, drawn, because).Any(ground.AZoneLimits)) because.Add(PhyllotaxisRoles.ZoneLeavesNoRoom);

        return new VillageDrawing(
            new DrawnLayout(
                [.. DrawnThings.Of(village, ground.Frame, request.Elements), .. DrawnThings.RoundTheVillage(drawn, ground.Frame, facilities, core.Centre)],
                [.. village.PlotsWherePeopleLive],
                [.. village.PlotsWherePeopleWorkOrGather],
                [.. village.PlotsAndStreets],
                PlotOverlaps.Count(
                [
                    .. village.Homes.Select(home => home.OnTheGround), .. village.Services.Select(service => service.OnTheGround),
                    .. drawn.OnUrbanLand, .. drawn.OnFoodLand, .. drawn.Lanes.SelectMany(lane => lane.Pieces),
                ]),
                VillageLand.SquareMetresOf(village)),
            because,
            [
                .. drawn.Technical.NotPlaced.Select(missing => facilities.Plots[missing.Wanted.Facility]),
                .. drawn.FoodBuildings.NotPlaced.Select(missing => facilities.Plots[missing.Wanted.Building]),
            ]) { ReservoirsAfterTheVillage = drawn.ReservoirsAfterTheVillage };
    }

    private static IEnumerable<LandUse> UsesWithoutRoom(DrawnVillage village, DrawnFacilities drawn, IReadOnlyList<Role> because) =>
    [
        .. village.HomesMissing.Count > 0 ? [LandUse.Homes] : Array.Empty<LandUse>(),
        .. village.ServicesNotPlaced.Select(service => service.Use),
        .. because.Contains(PhyllotaxisRoles.MobilityHubDoesNotFit) ? [LandUse.Services] : Array.Empty<LandUse>(),
        .. drawn.Technical.NotPlaced.Any(missing => missing.Because == WhyNoPlot.NoRoom) ? [LandUse.TechnicalFacilities] : Array.Empty<LandUse>(),
        .. drawn.FoodBuildings.NotPlaced.Count > 0 || drawn.Greenhouses.NotPlaced.Count > 0 ? [LandUse.FoodProduction] : Array.Empty<LandUse>(),
    ];

    private static Role ReasonFor(WhyNoPlot because) => because switch
    {
        WhyNoPlot.NoRoom => PhyllotaxisRoles.TechnicalPlotDoesNotFit,
        WhyNoPlot.NoWay => PhyllotaxisRoles.TechnicalPlotWithoutAWay,
        WhyNoPlot.WindNotKnown => PhyllotaxisRoles.WindDirectionNotKnown,
        _ => throw new ArgumentOutOfRangeException(nameof(because), because, null),
    };

    private static bool AreTooClose(IReadOnlyList<Point> entrances, Border border, double leastShareOfTheDiagonal) =>
        entrances.Count > 1 && LongestDistanceAmong(entrances) < leastShareOfTheDiagonal * LongestDistanceAmong(border.Corners);

    private static double LongestDistanceAmong(IReadOnlyList<Point> points) => points.Max(one => points.Max(one.DistanceTo));
}
