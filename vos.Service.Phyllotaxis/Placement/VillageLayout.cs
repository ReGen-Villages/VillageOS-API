namespace vos.Service.Phyllotaxis.Placement;

// NearService names the service whose block the land lies nearest to, or none for the middle of the village.
public sealed record BesideWanted(ServiceWanted Wanted, string? NearService);

// Services stand in the order in which they choose their place, and homes with the densest kind first.
public sealed record VillageWanted(
    IReadOnlyList<HomesWanted> Homes, IReadOnlyList<ServiceWanted> Services, IReadOnlyList<BesideWanted> Beside, int Neighbourhoods, IReadOnlyList<Point> Entrances)
{
    public FacilitiesWanted? Facilities { get; init; }
}

public sealed record LayoutAssumptions(
    double SmallestBlockSideMetres,
    double LongestBlockSideMetres,
    double BlockSideStepMetres,
    double LongestWalkMetres,
    double StreetInsideBlocksMetres,
    double StreetBetweenNeighbourhoodsMetres,
    double LeastStreetAtAHomeMetres,
    double DepthToWidthRatio,
    double KeptClearCostFactor,
    BlockAssumptions Block,
    HomeAssumptions Home);

public sealed record DrawnBlock(BlockSlot Slot, IReadOnlyList<Point> Outline, int Neighbourhood);

public sealed record DrawnVillage(
    double BlockSideMetres,
    IReadOnlyList<DrawnBlock> Blocks,
    IReadOnlyList<Street> Streets,
    IReadOnlyList<ServicePlot> Services,
    IReadOnlyList<HomePlot> Homes,
    IReadOnlyList<ServiceWanted> ServicesNotPlaced,
    IReadOnlyList<HomesMissing> HomesMissing,
    IReadOnlyList<Point> EntrancesNotJoined,
    IReadOnlyList<BlockSlot> BlocksNotJoined,
    DrawnFacilities? Facilities)
{
    public IEnumerable<GroundRectangle> PlotsAndStreets => Homes.Select(home => home.OnTheGround)
        .Concat(Services.Select(service => service.OnTheGround))
        .Concat(Facilities?.OnUrbanLand ?? [])
        .Concat(Facilities?.OnFoodLand ?? [])
        .Concat(Streets.SelectMany(street => street.Pieces));

    public IEnumerable<GroundRectangle> PlotsWherePeopleLive => Homes.Select(home => home.OnTheGround)
        .Concat(Services.Where(service => service.Wanted.PeopleLiveThere).Select(service => service.OnTheGround));

    public IEnumerable<GroundRectangle> PlotsWherePeopleWorkOrGather => Services
        .Where(service => !service.Wanted.IsOpenLand && !service.Wanted.PeopleLiveThere).Select(service => service.OnTheGround)
        .Concat(Facilities?.PlotsWherePeopleWorkOrGather ?? []);
}

public sealed class VillageLayout
{
    private sealed record Trial(
        BlockGrid Grid, IReadOnlyList<Block> Taken, Neighbourhoods Neighbourhoods, ServicePlacement Services, IReadOnlyList<GridStreet> Streets, HomePlacement Homes)
    {
        public int ServicesMissing => Services.NotPlaced.Count;
        public int HomesMissing => Homes.Missing.Sum(missing => missing.Homes);
        public bool HoldsAll => ServicesMissing == 0 && HomesMissing == 0;
        public bool HoldsAsMuchAs(Trial other) => ServicesMissing <= other.ServicesMissing && HomesMissing <= other.HomesMissing;
        public double LandSquareMetres => Taken.Count * Math.Pow(Grid.SideMetres + Grid.StreetBetweenBlocksMetres, 2);
    }

    private readonly VillageGround _ground;
    private readonly VillageWanted _wanted;
    private readonly LayoutAssumptions _assumptions;

    private VillageLayout(VillageGround ground, VillageWanted wanted, LayoutAssumptions assumptions)
    {
        _ground = ground;
        _wanted = wanted;
        _assumptions = assumptions;
    }

    public static DrawnVillage Draw(VillageGround ground, VillageWanted wanted, LayoutAssumptions assumptions)
    {
        var layout = new VillageLayout(ground, wanted, assumptions);
        return layout.Finished(layout.Sides().Select(layout.SmallestWith)
            .OrderBy(trial => trial.ServicesMissing).ThenBy(trial => trial.HomesMissing).ThenBy(trial => trial.LandSquareMetres).First());
    }

    private IEnumerable<double> Sides()
    {
        var steps = (int)Math.Floor((_assumptions.LongestBlockSideMetres - _assumptions.SmallestBlockSideMetres) / _assumptions.BlockSideStepMetres);
        return Enumerable.Range(0, Math.Max(0, steps) + 1).Select(step => _assumptions.SmallestBlockSideMetres + step * _assumptions.BlockSideStepMetres);
    }

    private Trial SmallestWith(double sideMetres)
    {
        var betweenBlocks = _wanted.Neighbourhoods > 1 ? _assumptions.StreetBetweenNeighbourhoodsMetres : _assumptions.StreetInsideBlocksMetres;
        var grid = new BlockGrid(_ground, sideMetres, betweenBlocks, _assumptions.LongestWalkMetres, _assumptions.Block);
        var outward = grid.Outward().ToList();
        var landWanted = _wanted.Services.Sum(service => service.SquareMetres)
            + _wanted.Homes.Sum(homes => Math.Ceiling((double)homes.Homes / homes.HomesOnAPlot) * homes.PlotSquareMetres);

        var (tooFew, enough) = (0, Math.Clamp((int)Math.Ceiling(landWanted / (sideMetres * sideMetres)), 1, outward.Count));
        var trial = With(grid, outward, enough);
        while (!trial.HoldsAll && enough < outward.Count)
        {
            tooFew = enough;
            enough = Math.Min(outward.Count, enough * 5 / 4 + 1);
            trial = With(grid, outward, enough);
        }

        var most = trial;
        if (!most.HoldsAll) tooFew = 0;
        while (enough - tooFew > 1)
        {
            var between = (tooFew + enough) / 2;
            if (With(grid, outward, between) is var smaller && smaller.HoldsAsMuchAs(most)) (trial, enough) = (smaller, between);
            else tooFew = between;
        }

        return trial;
    }

    private Trial With(BlockGrid grid, IReadOnlyList<Block> outward, int blocks)
    {
        IReadOnlyList<Block> taken = [.. outward.Take(blocks)];
        var neighbourhoods = grid.NeighbourhoodsOf(taken, _wanted.Neighbourhoods);
        var inside = _assumptions.StreetInsideBlocksMetres;
        var roundTheBlocks = VillageStreets.RoundTheBlocks(_ground, grid, taken, inside);
        var services = ServicePlots.Place(
            _ground, grid, taken, neighbourhoods.Centres, roundTheBlocks, _wanted.Services, inside, _assumptions.DepthToWidthRatio);
        var streets = VillageStreets.WithCrossings(_ground, grid, taken, roundTheBlocks, services.Placed, inside);
        var homes = HomePlots.Place(
            _ground, grid, taken, services.Placed, streets, _wanted.Homes, inside, _assumptions.LeastStreetAtAHomeMetres, _assumptions.DepthToWidthRatio, _assumptions.Home);
        return new Trial(grid, taken, neighbourhoods, services, streets, homes);
    }

    private DrawnVillage Finished(Trial trial)
    {
        var width = trial.Grid.StreetBetweenBlocksMetres;
        var fromEntrances = _wanted.Entrances
            .Select(entrance => (Entrance: entrance, Street: VillageStreets.FromAnEntrance(_ground, entrance, trial.Streets, width, _assumptions.KeptClearCostFactor)))
            .ToList();
        var toBlocksApart = trial.Taken
            .Where(block => block.JoinedAcrossFrom is not null)
            .Select(block => (Block: block.Slot, Street: VillageStreets.ToABlockApart(
                _ground, trial.Grid, block.Slot, block.JoinedAcrossFrom!.Value, width, _assumptions.KeptClearCostFactor)))
            .ToList();
        List<Street> outside =
        [
            .. fromEntrances.Select(joined => joined.Street).OfType<Street>(),
            .. toBlocksApart.Select(joined => joined.Street).OfType<Street>(),
        ];
        IReadOnlyList<GridStreet> streets = [.. trial.Streets, .. trial.Homes.StreetsBehind];
        IReadOnlyList<GroundRectangle> standing =
        [
            .. trial.Homes.Placed.Select(home => home.OnTheGround),
            .. trial.Services.Placed.Select(service => service.OnTheGround),
            .. streets.SelectMany(street => street.PiecesKeptFree(_ground.Frame)),
            .. outside.SelectMany(street => street.Pieces),
        ];
        IReadOnlyList<Street> streetsOnTheGround = [.. streets.Select(street => street.OnTheGround(_ground.Frame)), .. outside];
        var facilities = _wanted.Facilities is { } facilitiesWanted ? FacilitiesOf(trial, standing, streetsOnTheGround, facilitiesWanted) : null;
        var hubsAndPlants = facilities?.PlaceHubsAndPlants([.. fromEntrances.Select((joined, position) => new EntranceStreet(position, joined.Entrance, joined.Street))]);
        IEnumerable<GroundRectangle> hubsPlantsAndLanes = hubsAndPlants is not { } placed ? [] :
        [
            .. placed.Hubs.Placed.Select(hub => hub.OnTheGround),
            .. placed.Technical.Placed.SelectMany(plot => (plot.Lane?.Pieces ?? []).Prepend(plot.OnTheGround)),
        ];
        var beside = BesideTheVillage.Place(
            _ground, trial.Grid, trial.Taken, [.. _wanted.Beside.Select(land => (land.Wanted, BlockOf(land.NearService, trial)))], [.. standing, .. hubsPlantsAndLanes]);
        var onFoodLand = facilities?.PlaceOnFoodLand(beside.Placed.Select(plot => plot.OnTheGround));
        var drawnFacilities = hubsAndPlants is { } outsideTheBlocks && onFoodLand is { } food
            ? new DrawnFacilities(outsideTheBlocks.Hubs, outsideTheBlocks.Technical, food.FoodBuildings, food.Greenhouses)
            : null;

        return new DrawnVillage(
            trial.Grid.SideMetres,
            [.. trial.Taken.Zip(trial.Neighbourhoods.NumberOfEachBlock, (block, number) => new DrawnBlock(block.Slot, trial.Grid.OutlineOf(block.Slot), number))],
            [.. streetsOnTheGround, .. drawnFacilities?.Lanes ?? []],
            [.. trial.Services.Placed, .. beside.Placed],
            trial.Homes.Placed,
            [.. trial.Services.NotPlaced, .. beside.NotPlaced],
            trial.Homes.Missing,
            [.. fromEntrances.Where(joined => joined.Street is null).Select(joined => joined.Entrance)],
            [.. toBlocksApart.Where(joined => joined.Street is null).Select(joined => joined.Block)],
            drawnFacilities);
    }

    // The blocks stand too, so that nothing is placed in the gardens behind the homes.
    private VillageFacilities FacilitiesOf(Trial trial, IEnumerable<GroundRectangle> standing, IReadOnlyList<Street> streets, FacilitiesWanted wanted)
    {
        var middle = _ground.Frame.ToGround(new(0, 0));
        var blocks = trial.Taken.Select(block => _ground.OnTheGround(trial.Grid.RectangleOf(block.Slot))).ToList();
        var village = new VillageDrawnSoFar(
            middle, blocks.SelectMany(block => block.Corners).Max(middle.DistanceTo), [.. trial.Homes.Placed.Select(home => home.OnTheGround)], streets);
        return new VillageFacilities(new FreeGround(_ground, [.. standing, .. blocks]), _ground.Grid, village, _ground.Frame.BearingBeforeTheBendDegrees, wanted);
    }

    private static BlockSlot BlockOf(string? service, Trial trial) =>
        trial.Services.Placed.FirstOrDefault(plot => plot.Wanted.Service == service)?.Block ?? BlockSlot.Middle;
}
