namespace vos.Service.Phyllotaxis.Placement;

// Parks and sport grounds in free blocks that touch the village, each plot at most one block large.
public static class BesideTheVillage
{
    private const double RoundingSquareMetres = 1e-6;

    public static ServicePlacement Place(
        VillageGround ground, BlockGrid blocks, IReadOnlyList<Block> taken, IReadOnlyList<(ServiceWanted Service, BlockSlot Near)> wanted, IReadOnlyList<Street> streetsOutside)
    {
        var village = taken.Select(block => block.Slot).ToHashSet();
        var streets = streetsOutside.SelectMany(street => street.Pieces).ToList();
        var free = blocks.FreeBeside(village).ToList();
        List<ServicePlot> placed = [];
        List<ServiceWanted> notPlaced = [];
        foreach (var (service, near) in wanted)
        {
            var missing = 0.0;
            foreach (var squareMetres in PartsOf(service.SquareMetres, blocks.SideMetres * blocks.SideMetres))
            {
                var plot = free.OrderBy(near.StepsSquaredTo).SelectMany(slot => PlotsIn(slot, squareMetres, village, blocks).Select(inTheGrid =>
                        new ServicePlot(service with { SquareMetres = squareMetres }, slot, inTheGrid, ground.OnTheGround(inTheGrid))))
                    .FirstOrDefault(candidate => ground.Allows(candidate.OnTheGround) && !streets.Any(candidate.OnTheGround.Overlaps));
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

    private static IEnumerable<StreetRectangle> PlotsIn(BlockSlot slot, double squareMetres, HashSet<BlockSlot> village, BlockGrid blocks)
    {
        var block = blocks.RectangleOf(slot);
        var depth = squareMetres / blocks.SideMetres;
        return slot.Beside.Where(village.Contains).Select(neighbour => (neighbour.Along - slot.Along, neighbour.Across - slot.Across) switch
        {
            (1, _) => block with { Along = block.EndAlong - depth, LengthAlong = depth },
            (-1, _) => block with { LengthAlong = depth },
            (_, 1) => block with { Across = block.EndAcross - depth, LengthAcross = depth },
            _ => block with { LengthAcross = depth },
        });
    }
}
