using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public sealed record HomesOnAPlot(PlanePoint Middle, IReadOnlyList<PlanePoint> CornersOfTheBuilding, int Homes);

public sealed record EmergencyAssumptions(
    double NarrowestStreetMetres, double FarthestHomeFromAStreetMetres, double FarthestEntranceFromAStreetMetres, double LongestShortDeadEndMetres);

public sealed record EmergencyRoutes(
    IReadOnlyList<int> PlotsNotReached,
    int HomesReached,
    double? MeanRouteMetres,
    double? LongestRouteMetres,
    double? LongestDriveFromTheStationMetres,
    double? LongestReachFromAStreetMetres,
    int HomesBehindOneStreet,
    int HomesInAShortDeadEnd,
    int HomesThatDependOnOneEntrance,
    double LongestDeadEndMetres,
    int EntrancesJoined,
    int HomesCutOffByTheStorm,
    double StreetToRaiseMetres)
{
    // A route is measured along the streets, from the entrance's to the home's nearest point on them.
    public static EmergencyRoutes Of(
        IReadOnlyList<Street> streets, IReadOnlyList<PlanePoint> entrances, IReadOnlyList<HomesOnAPlot> plots, PlanePoint? station,
        Func<PlanePoint, bool> isUnderWaterInTheStorm, EmergencyAssumptions assumptions)
    {
        var wideStreets = streets.Where(street => street.WidthMetres >= assumptions.NarrowestStreetMetres).ToList();
        var network = StreetNetwork.Of(
            wideStreets,
            [
                .. plots.Select(plot => (plot.Middle, assumptions.FarthestHomeFromAStreetMetres)),
                .. entrances.Select(entrance => (entrance, assumptions.FarthestEntranceFromAStreetMetres)),
                .. station is { } place ? [(place, assumptions.FarthestHomeFromAStreetMetres)] : Array.Empty<(PlanePoint, double)>(),
            ]);
        var plotNodes = network.Places.Take(plots.Count).Select(place => place?.Node).ToList();
        var entranceNodes = network.Places.Skip(plots.Count).Take(entrances.Count).OfType<PlaceInTheNetwork>().Select(place => place.Node).ToList();
        var stationNode = station is null ? null : network.Places[^1]?.Node;

        double Length(int piece) => network.Pieces[piece].LengthMetres;
        bool IsReachedBy(Ways ways, int plot) => plotNodes[plot] is { } node && ways.Reach(node);
        double? LongestOf(Ways ways, IReadOnlyList<int> among) =>
            among.Count > 0 && among.All(plot => IsReachedBy(ways, plot)) ? among.Max(plot => ways.Costs[plotNodes[plot]!.Value]) : null;

        var fromEntrances = network.CheapestWaysFrom(entranceNodes, Length);
        var reached = Enumerable.Range(0, plots.Count).Where(plot => IsReachedBy(fromEntrances, plot)).ToList();
        var homesReached = reached.Sum(plot => plots[plot].Homes);
        int HomesLostBy(Ways ways) => reached.Where(plot => !IsReachedBy(ways, plot)).Sum(plot => plots[plot].Homes);

        var homesAt = new int[network.Nodes.Count];
        foreach (var plot in reached) homesAt[plotNodes[plot]!.Value] += plots[plot].Homes;
        var singleWays = SingleWays.Of(network, entranceNodes, homesAt, assumptions.LongestShortDeadEndMetres);

        var underWater = network.Pieces.Select(piece => isUnderWaterInTheStorm(network.MiddleOf(piece))).ToArray();
        var inTheStorm = network.CheapestWaysFrom(entranceNodes, piece => underWater[piece] ? double.PositiveInfinity : Length(piece));

        return new(
            [.. Enumerable.Range(0, plots.Count).Except(reached)],
            homesReached,
            homesReached > 0 ? reached.Sum(plot => plots[plot].Homes * fromEntrances.Costs[plotNodes[plot]!.Value]) / homesReached : null,
            LongestOf(fromEntrances, reached),
            stationNode is { } start ? LongestOf(network.CheapestWaysFrom([start], Length), reached) : null,
            LongestReach(wideStreets, reached.SelectMany(plot => plots[plot].CornersOfTheBuilding)),
            singleWays.HomesBehindOnePiece,
            singleWays.HomesInAShortDeadEnd,
            Enumerable.Range(0, entranceNodes.Count)
                .Select(blocked => HomesLostBy(network.CheapestWaysFrom(entranceNodes.Where((_, entrance) => entrance != blocked), Length)))
                .DefaultIfEmpty(0).Max(),
            singleWays.LongestDeadEndMetres,
            entranceNodes.Count,
            HomesLostBy(inTheStorm),
            MetresToRaise(network, entranceNodes, reached.Where(plot => !IsReachedBy(inTheStorm, plot)).Select(plot => plotNodes[plot]!.Value), underWater));
    }

    private static double? LongestReach(IReadOnlyList<Street> streets, IEnumerable<PlanePoint> corners)
    {
        var lines = streets.Select(street => new StreetLine(street)).Where(line => line.LengthMetres > 0).ToList();
        return corners.Select(corner => (double?)lines.Min(line => line.NearestTo(corner).MetresAway)).Max();
    }

    // Enough to join every home the storm cuts off: the nearest first, and a street raised for one counts as dry for the next.
    private static double MetresToRaise(StreetNetwork network, IReadOnlyList<int> entrances, IEnumerable<int> cutOff, IReadOnlyList<bool> underWater)
    {
        var stillWet = underWater.ToArray();
        var notJoined = cutOff.ToList();
        var metres = 0d;
        while (true)
        {
            var ways = network.CheapestWaysFrom(entrances, piece => stillWet[piece] ? network.Pieces[piece].LengthMetres : 0);
            notJoined.RemoveAll(home => ways.Costs[home] == 0);
            if (notJoined.Count == 0) return metres;

            var node = notJoined.MinBy(home => ways.Costs[home]);
            metres += ways.Costs[node];
            for (; ways.LastPieces[node] is { } piece; node = network.Pieces[piece].OtherEnd(node)) stillWet[piece] = false;
        }
    }
}
