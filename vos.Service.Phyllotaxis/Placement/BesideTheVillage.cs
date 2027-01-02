namespace vos.Service.Phyllotaxis.Placement;

// Parks and sport grounds in free blocks that touch the village, each plot at most one block large.
public static class BesideTheVillage
{
    private const double RoundingSquareMetres = 1e-6;

    public static ServicePlacement Place(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<Block> taken, IReadOnlyList<(ServiceWanted Service, BlockSlot Near)> wanted, IReadOnlyList<GroundRectangle> standing)
    {
        var village = taken.Select(block => block.Slot).ToHashSet();
        var free = blocks.FreeBeside(village).ToList();
        List<ServicePlot> placed = [];
        List<ServiceWanted> notPlaced = [];
        foreach (var (service, near) in wanted)
        {
            var missing = 0.0;
            foreach (var squareMetres in PartsOf(service.SquareMetres, blocks.SideMetres * blocks.SideMetres))
            {
                var part = service with { SquareMetres = squareMetres };
                var plot = free.OrderBy(near.StepsSquaredTo).SelectMany(slot => PlotsIn(slot, part, village, ground, blocks))
                    .FirstOrDefault(candidate => !standing.Concat(placed.Select(other => other.OnTheGround)).Any(candidate.OnTheGround.Overlaps)
                        && ground.Allows(candidate.OnTheGround, service.Use));
                if (plot is null)
                {
                    missing += squareMetres;
                    continue;
                }

                placed.Add(plot);
                free.Remove(plot.Block);
            }

            if (missing > 0) notPlaced.Add(service with { SquareMetres = missing });
        }

        return new ServicePlacement(placed, notPlaced);
    }

    private static IEnumerable<double> PartsOf(double squareMetres, double blockSquareMetres)
    {
        for (var left = squareMetres; left > RoundingSquareMetres; left -= blockSquareMetres)
            yield return Math.Min(left, blockSquareMetres);
    }

    private static IEnumerable<ServicePlot> PlotsIn(BlockSlot slot, ServiceWanted wanted, HashSet<BlockSlot> village, VillageGround ground, BlockGrid blocks)
    {
        var block = blocks.RectangleOf(slot);
        return from neighbour in slot.Beside.Where(village.Contains)
               let front = FrontTowards(neighbour, slot, block)
               let inTheGrid = front.PlotAt(front.From, blocks.SideMetres, wanted.SquareMetres / blocks.SideMetres)
               select new ServicePlot(wanted, slot, inTheGrid, front.BehindTheCurve(ground.Frame, inTheGrid));
    }

    private static StreetFront FrontTowards(BlockSlot neighbour, BlockSlot slot, StreetRectangle block) =>
        (neighbour.Along - slot.Along, neighbour.Across - slot.Across) switch
        {
            (1, _) => new(block.Across, block.EndAcross, block.EndAlong, false, false),
            (-1, _) => new(block.Across, block.EndAcross, block.Along, false, true),
            (_, 1) => new(block.Along, block.EndAlong, block.EndAcross, true, false),
            _ => new(block.Along, block.EndAlong, block.Across, true, true),
        };
}
