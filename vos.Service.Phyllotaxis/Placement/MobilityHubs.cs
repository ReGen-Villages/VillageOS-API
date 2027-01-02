namespace vos.Service.Phyllotaxis.Placement;

public sealed record HubAssumptions(double FarthestFromItsEntranceMetres, double LongestSideMetres);

public sealed record EntranceStreet(long Entrance, Point At, Street? Street);

public sealed record MobilityHub(long Entrance, GroundRectangle OnTheGround);

public sealed record HubPlacement(IReadOnlyList<MobilityHub> Placed, IReadOnlyList<long> EntrancesWithoutRoom);

// A hub that does not fit is named and not built higher, because the study counts its land at the levels a person set.
public static class MobilityHubs
{
    private const double StepAlongTheStreetMetres = 5;
    private static readonly double[] LengthToDepthRatios = [2, 1.5, 1];

    public static HubPlacement Place(FreeGround ground, IReadOnlyList<EntranceStreet> entrances, double squareMetresEach, HubAssumptions assumptions)
    {
        List<MobilityHub> placed = [];
        List<long> withoutRoom = [];
        foreach (var entrance in entrances)
        {
            if (PlotsFor(entrance, squareMetresEach, assumptions).FirstOrDefault(plot => ground.IsFree(plot, LandUse.Services)) is not { } plot)
            {
                withoutRoom.Add(entrance.Entrance);
                continue;
            }

            ground.Take(plot);
            placed.Add(new MobilityHub(entrance.Entrance, plot));
        }

        return new HubPlacement(placed, withoutRoom);
    }

    private static IEnumerable<GroundRectangle> PlotsFor(EntranceStreet entrance, double squareMetres, HubAssumptions assumptions) =>
        entrance.Street is not { } street ? [] :
            from step in Enumerable.Range(0, (int)(assumptions.FarthestFromItsEntranceMetres / StepAlongTheStreetMetres) + 1)
            from length in LengthsOf(squareMetres, assumptions.LongestSideMetres)
            from plot in street.PlotsBesideIt(step * StepAlongTheStreetMetres + length / 2, length, squareMetres / length)
            where plot.Middle.DistanceTo(entrance.At) <= assumptions.FarthestFromItsEntranceMetres
            select plot;

    private static IEnumerable<double> LengthsOf(double squareMetres, double longestSideMetres) =>
        squareMetres > longestSideMetres * longestSideMetres
            ? []
            : LengthToDepthRatios.Select(ratio => Math.Min(Math.Sqrt(squareMetres * ratio), longestSideMetres)).Distinct();
}
