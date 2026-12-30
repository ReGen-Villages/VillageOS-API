namespace vos.Service.Phyllotaxis.Placement;

// Reach is the distance from the middle to the farthest corner of the village.
public sealed record VillageDrawnSoFar(Point Middle, double ReachMetres, IReadOnlyList<GroundRectangle> Homes, IReadOnlyList<Street> Streets);

public enum WhyNoPlot
{
    NoRoom,
    NoWay,
    WindNotKnown,
}

// Because is set when there is no plot.
internal sealed record PlotFound(GroundRectangle? OnTheGround, Street? Lane, WhyNoPlot? Because);

internal static class RoundTheVillage
{
    private const double StepOutwardsMetres = 15;
    private const int StepRoundDegrees = 10;
    private static readonly double[] LengthToDepthRatios = [2, 1];

    public static IEnumerable<Point> Middles(VillageDrawnSoFar village, double farthestMetres) =>
        from step in Enumerable.Range(0, (int)(farthestMetres / StepOutwardsMetres) + 1)
        from turn in Enumerable.Range(0, 360 / StepRoundDegrees)
        select StreetFrame.Straight(village.Middle, turn * StepRoundDegrees).ToGround(new(village.ReachMetres + step * StepOutwardsMetres, 0));

    // Takes the ground of the plot and of its lane.
    public static PlotFound TakeFirst(
        FreeGround ground, VillageDrawnSoFar village, IEnumerable<Point> middles, double squareMetres, double laneMetres, bool mayFlood = false,
        Func<GroundRectangle, bool>? isAllowed = null)
    {
        var because = WhyNoPlot.NoRoom;
        foreach (var plot in middles.SelectMany(middle => PlotsAt(middle, village.Middle, squareMetres)))
        {
            if (!ground.IsFree(plot, mayFlood) || isAllowed?.Invoke(plot) == false) continue;
            because = WhyNoPlot.NoWay;
            if (AccessLanes.To(plot, ground, village.Streets, laneMetres, mayFlood) is not { } access) continue;

            ground.Take(plot);
            foreach (var piece in access.Lane?.Pieces ?? []) ground.Take(piece);
            return new PlotFound(plot, access.Lane, null);
        }

        return new PlotFound(null, null, because);
    }

    // With the long side towards the village.
    private static IEnumerable<GroundRectangle> PlotsAt(Point at, Point villageMiddle, double squareMetres)
    {
        var acrossTheWayOut = double.RadiansToDegrees(Math.Atan2(at.East - villageMiddle.East, at.North - villageMiddle.North)) + 90;
        return LengthToDepthRatios.Select(ratio => Math.Sqrt(squareMetres * ratio))
            .Select(length => new GroundRectangle(at, length, squareMetres / length, acrossTheWayOut));
    }
}
