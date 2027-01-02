using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public sealed record PlaceOnTheGround(Point Centre, double HeightMetres, double SlopePercent);

public sealed record FirstPlaces(
    PlaceOnTheGround? VillageCore,
    IReadOnlyList<PlaceOnTheGround> Reservoirs,
    IReadOnlyList<PlaceOnTheGround> WindTurbines,
    int? WindTurbinesThatFit,
    IReadOnlyList<KeepClear> NoWindTurbineIn,
    IReadOnlyList<Role> FoundNoPlaceBecause)
{
    public static FirstPlaces None(IReadOnlyList<Role> because) => new(null, [], [], null, [], because);

    public static FirstPlaces WorkOut(SiteGround ground, VillageSize village, PlacementInputs inputs, int reservoirsHeld)
    {
        var grid = ground.Grid;
        var candidates = ReservoirPlaces.BestCells(grid, ReservoirPlaces.Scores(grid, inputs.Reservoir), inputs.Reservoir);
        var zoned = ground.Under(StreetFrame.Straight(grid.Middle, 0));
        var core = CoreSites.Best(
            grid, village.BuiltRadiusMetres, village.CoreRadiusMetres, ground.RadiusMetres,
            candidates.Count > 0 ? new ReservoirCell(candidates[0].Cell, village.ReservoirRadiusMetres) : null, inputs.Core,
            point => zoned.AZoneForbids(point, LandUse.Homes));
        if (core is null) return None([PhyllotaxisRoles.GroundNotKnown]);

        var middleOfTheVillage = grid.CentreOf(core.Cell);
        var reservoirs = ReservoirPlaces.Pick(
            grid, candidates, ground.Border, grid.Middle, middleOfTheVillage, village.BuiltRadiusMetres, village.ReservoirRadiusMetres, inputs.Reservoir,
            centre => zoned.ZonesAllowAReservoir(centre, village.ReservoirRadiusMetres));

        List<Role> because = [];
        if (!ground.Border.HoldsCircle(middleOfTheVillage, village.BuiltRadiusMetres)) because.Add(PhyllotaxisRoles.BuiltLandDoesNotFit);
        if (core.InKeptClearGround) because.Add(PhyllotaxisRoles.NoDryGroundForTheCore);
        if (core.MeanSlopePercent > inputs.Core.WalkingSlopePercent || core.SteepShare > inputs.Core.SteepGroundShare)
            because.Add(PhyllotaxisRoles.NoGentleGroundForTheCore);

        var villageCore = new PlaceOnTheGround(middleOfTheVillage, core.HeightMetres, core.MeanSlopePercent);
        return new FirstPlaces(villageCore, Reservoirs: [], WindTurbines: [], WindTurbinesThatFit: null, NoWindTurbineIn: [], because)
            .WithReservoirs(reservoirs, reservoirsHeld, ground, village, inputs);
    }

    public FirstPlaces WithReservoirs(
        IReadOnlyList<ReservoirPlace> reservoirs, int reservoirsHeld, SiteGround ground, VillageSize village, PlacementInputs inputs) => this with
    {
        Reservoirs = [.. reservoirs.Select(place => new PlaceOnTheGround(place.Centre, place.HeightMetres, place.SlopePercent))],
        NoWindTurbineIn = TurbinePlaces.AroundVillageAndReservoirs(
            ground.Grid, VillageCore is { } core ? ground.Grid.NearestCell(core.Centre) : null, village.BuiltRadiusMetres, reservoirs, inputs.WindTurbineClearance),
        FoundNoPlaceBecause =
        [
            .. FoundNoPlaceBecause.Where(reason => reason != PhyllotaxisRoles.TooFewReservoirPlaces && reason != PhyllotaxisRoles.ZoneLeavesNoRoom),
            .. reservoirs.Count < reservoirsHeld ? NoRoomFor(LandUse.Reservoirs, PhyllotaxisRoles.TooFewReservoirPlaces, ground) : [],
        ],
    };

    // The drawn village can reach past the circle its built land is counted as, so the turbines wait for its plots.
    public FirstPlaces WithWindTurbines(SiteGround ground, PlacementInputs inputs, DrawnLayout? layout)
    {
        var drawn = new DrawnGround(
            layout?.PlotsLivedOn ?? [], inputs.WindTurbineClearance.ClearOfVillageMetres,
            layout?.Workplaces ?? [], inputs.WindTurbineClearance.ClearOfWorkplacesMetres,
            layout?.PlotsAndStreets ?? []);
        var turbines = TurbinePlaces.Pick(ground.Grid, ground.Border, inputs.WindTurbineSpacingMetres, NoWindTurbineIn, drawn, inputs.WindTurbine,
            centre => ground.Zones.All(zone => zone.Allows(centre, LandUse.WindTurbines, ground.Border)));
        return this with
        {
            WindTurbines = [.. turbines.Take(inputs.WindTurbinePlacesShown).Select(place => At(ground.Grid, place.Centre))],
            WindTurbinesThatFit = turbines.Count,
            FoundNoPlaceBecause = turbines.Count > 0
                ? FoundNoPlaceBecause
                : [.. FoundNoPlaceBecause, .. NoRoomFor(LandUse.WindTurbines, PhyllotaxisRoles.NoWindTurbinePlace, ground)],
        };
    }

    private static IReadOnlyList<Role> NoRoomFor(LandUse use, Role reason, SiteGround ground) =>
        ground.AZoneLimits(use) ? [reason, PhyllotaxisRoles.ZoneLeavesNoRoom] : [reason];

    private static PlaceOnTheGround At(TerrainGrid grid, Point centre)
    {
        var cell = grid.IndexOf(grid.NearestCell(centre));
        return new PlaceOnTheGround(centre, grid.HeightMetres[cell], grid.SlopePercent[cell]);
    }
}
