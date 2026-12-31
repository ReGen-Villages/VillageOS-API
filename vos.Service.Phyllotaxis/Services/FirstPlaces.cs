using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

public sealed record PlaceOnTheGround(Point Centre, double HeightMetres, double SlopePercent);

public sealed record FirstPlaces(
    PlaceOnTheGround? VillageCore,
    IReadOnlyList<PlaceOnTheGround> Reservoirs,
    IReadOnlyList<PlaceOnTheGround> WindTurbines,
    int? WindTurbinesThatFit,
    PlaceOnTheGround? WastePlant,
    IReadOnlyList<Role> FoundNoPlaceBecause)
{
    public static FirstPlaces None(IReadOnlyList<Role> because) => new(null, [], [], null, null, because);

    public static FirstPlaces WorkOut(SiteGround ground, VillageSize village, PlacementInputs inputs, int reservoirsHeld)
    {
        var grid = ground.Grid;
        var candidates = ReservoirPlaces.BestCells(grid, ReservoirPlaces.Scores(grid, inputs.Reservoir), inputs.Reservoir);
        var core = CoreSites.Best(
            grid, village.BuiltRadiusMetres, village.CoreRadiusMetres, ground.RadiusMetres,
            candidates.Count > 0 ? new ReservoirCell(candidates[0].Cell, village.ReservoirRadiusMetres) : null, inputs.Core);
        if (core is null) return None([PhyllotaxisRoles.GroundNotKnown]);

        var middleOfTheVillage = grid.CentreOf(core.Cell);
        var reservoirs = ReservoirPlaces.Pick(
            grid, candidates, ground.Border, grid.Middle, middleOfTheVillage, village.BuiltRadiusMetres, village.ReservoirRadiusMetres, inputs.Reservoir);
        var keepClear = TurbinePlaces.AroundVillageAndReservoirs(grid, core.Cell, village.BuiltRadiusMetres, reservoirs, inputs.WindTurbineClearance);
        var turbines = TurbinePlaces.Pick(grid, ground.Border, inputs.WindTurbineSpacingMetres, keepClear, inputs.WindTurbine);
        var (wastePlant, noWastePlantBecause) = WastePlantOf(ground, village, inputs, middleOfTheVillage);

        List<Role> because = [];
        if (!ground.Border.HoldsCircle(middleOfTheVillage, village.BuiltRadiusMetres)) because.Add(PhyllotaxisRoles.BuiltLandDoesNotFit);
        if (core.InKeptClearGround) because.Add(PhyllotaxisRoles.NoDryGroundForTheCore);
        if (core.MeanSlopePercent > inputs.Core.WalkingSlopePercent || core.SteepShare > inputs.Core.SteepGroundShare)
            because.Add(PhyllotaxisRoles.NoGentleGroundForTheCore);
        if (reservoirs.Count < reservoirsHeld) because.Add(PhyllotaxisRoles.TooFewReservoirPlaces);
        if (turbines.Count == 0) because.Add(PhyllotaxisRoles.NoWindTurbinePlace);
        if (noWastePlantBecause is not null) because.Add(noWastePlantBecause);

        return new FirstPlaces(
            new PlaceOnTheGround(middleOfTheVillage, core.HeightMetres, core.MeanSlopePercent),
            [.. reservoirs.Select(place => new PlaceOnTheGround(place.Centre, place.HeightMetres, place.SlopePercent))],
            [.. turbines.Take(inputs.WindTurbinePlacesShown).Select(place => At(grid, place.Centre))],
            turbines.Count,
            wastePlant,
            because);
    }

    private static (PlaceOnTheGround? Place, Role? NoneBecause) WastePlantOf(
        SiteGround ground, VillageSize village, PlacementInputs inputs, Point middleOfTheVillage)
    {
        if (inputs.WindFromDegrees is not { } windFrom) return (null, PhyllotaxisRoles.WindDirectionNotKnown);

        var place = Placement.WastePlant.Place(
            middleOfTheVillage, village.BuiltRadiusMetres, village.BuiltWithGreenhousesRadiusMetres, inputs.WastePlantFromHomesMetres,
            windFrom, ground.Border, inputs.WastePlant);
        if (place is null) return (null, PhyllotaxisRoles.WastePlantDoesNotFit);
        return ground.Grid.IsBuildableInside(place.Centre)
            ? (At(ground.Grid, place.Centre), null)
            : (null, PhyllotaxisRoles.WastePlantOnGroundKeptClear);
    }

    private static PlaceOnTheGround At(TerrainGrid grid, Point centre)
    {
        var cell = grid.IndexOf(grid.NearestCell(centre));
        return new PlaceOnTheGround(centre, grid.HeightMetres[cell], grid.SlopePercent[cell]);
    }
}
