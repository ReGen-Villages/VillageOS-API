namespace vos.Service.Phyllotaxis.Placement;

// One side of a street along one block. Positions run along the street, and depth runs away from it.
internal readonly record struct StreetFront(double From, double To, double StreetEdge, bool RunsAlong, bool TowardsHigher)
{
    private const int PiecesOfAFront = 8;

    public static IReadOnlyList<StreetFront> InwardsFromTheEdgesOf(StreetRectangle part) =>
    [
        new(part.Along, part.EndAlong, part.Across, true, true),
        new(part.Along, part.EndAlong, part.EndAcross, true, false),
        new(part.Across, part.EndAcross, part.Along, false, true),
        new(part.Across, part.EndAcross, part.EndAlong, false, false),
    ];

    public StreetRectangle PlotAt(double position, double width, double depth)
    {
        var nearest = TowardsHigher ? StreetEdge : StreetEdge - depth;
        return RunsAlong ? new(position, nearest, width, depth) : new(nearest, position, depth, width);
    }

    public GroundRectangle OnTheGround(StreetFrame frame, StreetRectangle plot)
    {
        var atTheStreet = RunsAlong ? plot.Middle with { Across = StreetEdge } : plot.Middle with { Along = StreetEdge };
        var bearing = RunsAlong ? frame.BearingAt(atTheStreet) : frame.BearingBeforeTheBendDegrees;
        var half = TowardsHigher ? 0.5 : -0.5;
        var middle = StreetFrame.Straight(frame.ToGround(atTheStreet), bearing)
            .ToGround(RunsAlong ? new(0, half * plot.LengthAcross) : new(half * plot.LengthAlong, 0));
        return new(middle, plot.LengthAlong, plot.LengthAcross, bearing);
    }

    // A wide plot stands as far back as a street that curves towards it needs.
    public GroundRectangle BehindTheCurve(StreetFrame frame, StreetRectangle plot)
    {
        var atTheStreet = OnTheGround(frame, plot);
        if (!RunsAlong) return atTheStreet;

        var (streetEdge, towardsThePlot) = (StreetEdge, TowardsHigher ? 1 : -1);
        var plotFrame = StreetFrame.Straight(atTheStreet.Middle, atTheStreet.BearingDegrees);
        var cutIn = plot.LengthAcross / 2 + Enumerable.Range(0, PiecesOfAFront + 1)
            .Select(piece => new StreetPoint(plot.Along + plot.LengthAlong * piece / PiecesOfAFront, streetEdge))
            .Max(point => towardsThePlot * plotFrame.FromGround(frame.ToGround(point)).Across);
        return atTheStreet with { Middle = plotFrame.ToGround(new(0, towardsThePlot * cutIn)) };
    }
}
