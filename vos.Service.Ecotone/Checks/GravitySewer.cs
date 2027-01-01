using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public readonly record struct SewagePlace(PlanePoint Point, int Homes, double People);

public readonly record struct PipeSize(double DiameterMillimetres, double LeastGradientPercent);

public sealed record SewerAssumptions(
    double SewageLitresPerPersonPerDay, double Roughness, double LeastCoverMetres, double GreatestDepthMetres, double GreatestVelocityMetresPerSecond,
    double GreatestFillingShare, double ManholeSpacingMetres, double PeakFactorOfASmallVillage, double MostPeopleOfASmallVillage,
    double PeakFactorForOneThousandPeople, double PeakFactorExponent, double FarthestPlaceFromAStreetMetres);

public sealed record SewerPipe(
    IReadOnlyList<PlanePoint> Line, double LengthMetres, double DiameterMillimetres, double GradientPercent, double StartDepthMetres, double EndDepthMetres,
    double DeepestMetres, double PeakFlowLitresPerSecond, bool NeedsAPumpAtItsEnd, bool CarriesItsPeakFlow);

public sealed record GravitySewer(IReadOnlyList<SewerPipe> Pipes, int HomesNotJoined, int Manholes)
{
    private const double SecondsPerDay = 86_400;

    // Null when no street leads to the end point, or the height of the ground is not known somewhere along the pipes.
    public static GravitySewer? Of(
        IReadOnlyList<Street> streets, IReadOnlyList<SewagePlace> places, PlanePoint endPoint, Func<PlanePoint, double?> heightAt,
        IReadOnlyList<PipeSize> sizes, SewerAssumptions assumptions)
    {
        var network = StreetNetwork.Of(
            streets, [.. places.Select(place => place.Point).Append(endPoint).Select(point => (point, assumptions.FarthestPlaceFromAStreetMetres))]);
        if (network.Places[^1] is not { } end) return null;

        var ways = network.CheapestWaysFrom([end.Node], piece => network.Pieces[piece].LengthMetres);
        var peopleFrom = new double[network.Nodes.Count];
        var homesNotJoined = 0;
        for (var place = 0; place < places.Count; place++)
            if (network.Places[place] is { } joined && ways.Reach(joined.Node)) peopleFrom[joined.Node] += places[place].People;
            else homesNotJoined += places[place].Homes;

        int Next(int node) => network.Pieces[ways.LastPieces[node]!.Value].OtherEnd(node);
        var pipesInto = new int[network.Nodes.Count];
        var upstreamFirst = Enumerable.Range(0, network.Nodes.Count)
            .Where(node => ways.Reach(node) && node != end.Node).OrderByDescending(node => ways.Costs[node]).ToList();
        foreach (var node in upstreamFirst.Where(node => peopleFrom[node] > 0))
        {
            peopleFrom[Next(node)] += peopleFrom[node];
            pipesInto[Next(node)]++;
        }

        List<SewerPipe> pipes = [];
        var arriving = new Dictionary<int, (double LevelMetres, double DiameterMillimetres)>();
        var orderedSizes = sizes.OrderBy(size => size.DiameterMillimetres).ToList();
        foreach (var start in upstreamFirst.Where(node => peopleFrom[node] > 0 && pipesInto[node] != 1))
        {
            List<int> nodes = [start, Next(start)];
            while (nodes[^1] != end.Node && pipesInto[nodes[^1]] == 1) nodes.Add(Next(nodes[^1]));
            var ground = nodes.Select(node => heightAt(network.Nodes[node])).ToList();
            if (ground.Any(height => height is null)) return null;

            var above = arriving.TryGetValue(start, out var found) ? found : (LevelMetres: double.PositiveInfinity, DiameterMillimetres: 0);
            var (pipe, endLevel) = Lay(
                [.. nodes.Select(node => network.Nodes[node])], [.. nodes.Select(node => ways.Costs[start] - ways.Costs[node])], [.. ground.Select(height => height!.Value)],
                PeakFlow(peopleFrom[nodes[^2]], assumptions), above.LevelMetres, [.. orderedSizes.Where(size => size.DiameterMillimetres >= above.DiameterMillimetres)],
                assumptions);
            pipes.Add(pipe);
            arriving[nodes[^1]] = arriving.TryGetValue(nodes[^1], out var other)
                ? (Math.Min(other.LevelMetres, endLevel), Math.Max(other.DiameterMillimetres, pipe.DiameterMillimetres))
                : (endLevel, pipe.DiameterMillimetres);
        }

        var manholes = pipes.Sum(pipe => (int)Math.Ceiling(Math.Round(pipe.LengthMetres / assumptions.ManholeSpacingMetres, 6)));
        return new(pipes, homesNotJoined, pipes.Count > 0 ? manholes + 1 : 0);
    }

    private static double PeakFlow(double people, SewerAssumptions assumptions)
    {
        var factor = people <= assumptions.MostPeopleOfASmallVillage
            ? assumptions.PeakFactorOfASmallVillage
            : assumptions.PeakFactorForOneThousandPeople * Math.Pow(people / 1000, -assumptions.PeakFactorExponent);
        return people * assumptions.SewageLitresPerPersonPerDay / SecondsPerDay * factor;
    }

    // One straight fall from junction to junction, as shallow as the cover over the pipe and the pipes that arrive allow.
    private static (SewerPipe Pipe, double EndLevelMetres) Lay(
        IReadOnlyList<PlanePoint> line, IReadOnlyList<double> metresAlong, IReadOnlyList<double> ground, double peakFlow, double arrivingLevel,
        IReadOnlyList<PipeSize> sizes, SewerAssumptions assumptions)
    {
        var length = metresAlong[^1];
        var fallOfTheGround = (ground[0] - ground[^1]) / length;
        var fitting = sizes.Select(size => Fit(size, fallOfTheGround, assumptions)).ToList();
        var first = fitting.FindIndex(fit => peakFlow <= fit.LitresPerSecond);
        var (diameterMillimetres, gradient, _) = fitting[first >= 0 ? first : fitting.Count - 1];

        var coverAndPipe = assumptions.LeastCoverMetres + diameterMillimetres / 1000;
        var startLevel = Enumerable.Range(0, line.Count).Select(at => ground[at] - coverAndPipe + gradient * metresAlong[at]).Append(arrivingLevel).Min();
        double DepthAt(int at) => ground[at] - startLevel + gradient * metresAlong[at];

        var endDepth = DepthAt(line.Count - 1);
        var needsAPump = endDepth > assumptions.GreatestDepthMetres;
        return (
            new(line, length, diameterMillimetres, gradient * 100, DepthAt(0), endDepth, Enumerable.Range(0, line.Count).Max(DepthAt), peakFlow, needsAPump, first >= 0),
            ground[^1] - (needsAPump ? coverAndPipe : endDepth));
    }

    // Manning's formula for a round pipe that is filled as far as allowed. The pipe follows the ground between its own least fall and the fall that is too fast.
    private static (double DiameterMillimetres, double Gradient, double LitresPerSecond) Fit(PipeSize size, double fallOfTheGround, SewerAssumptions assumptions)
    {
        var diameter = size.DiameterMillimetres / 1000;
        var angle = 2 * Math.Acos(1 - 2 * assumptions.GreatestFillingShare);
        var wetArea = diameter * diameter / 8 * (angle - Math.Sin(angle));
        var velocityAtFullFall = Math.Pow(wetArea / (angle * diameter / 2), 2 / 3d) / assumptions.Roughness;
        var leastGradient = size.LeastGradientPercent / 100;
        var greatestGradient = Math.Max(leastGradient, Math.Pow(assumptions.GreatestVelocityMetresPerSecond / velocityAtFullFall, 2));
        var gradient = Math.Clamp(fallOfTheGround, leastGradient, greatestGradient);
        return (size.DiameterMillimetres, gradient, wetArea * velocityAtFullFall * Math.Sqrt(gradient) * 1000);
    }
}
