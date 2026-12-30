using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public sealed record HydrantPlaces(IReadOnlyList<PlanePoint> Hydrants, double? LongestDistanceMetres)
{
    private const double OnTheStreetWithinMetres = 1;

    // One at every spacing along the streets wide enough for one, then one more at the nearest such place to the plot that is farthest from any, until each plot is near enough.
    public static HydrantPlaces Of(
        IReadOnlyList<Street> streets, IReadOnlyList<PlanePoint> plots, double farthestPlotFromAStreetMetres, double narrowestStreetWithAHydrantMetres,
        HydrantSpacingStep rule)
    {
        var wideStreets = streets.Where(street => street.WidthMetres >= narrowestStreetWithAHydrantMetres).ToList();
        var network = StreetNetwork.Of(
            streets,
            [
                .. plots.Select(plot => (plot, farthestPlotFromAStreetMetres)),
                .. AlongTheStreets(wideStreets, rule.SpacingMetres).Select(hydrant => (hydrant, OnTheStreetWithinMetres)),
            ]);
        var fronts = network.Places.Take(plots.Count).OfType<PlaceInTheNetwork>().Select(place => place.Node).Distinct().ToList();
        var hydrants = network.Places.Skip(plots.Count).OfType<PlaceInTheNetwork>().Select(place => place.Node).Distinct().ToList();

        var wideLines = wideStreets.Select(street => new StreetLine(street)).Where(line => line.LengthMetres > 0).ToList();
        var whereOneMayStand = Enumerable.Range(0, network.Nodes.Count)
            .Where(node => wideLines.Any(line => line.NearestTo(network.Nodes[node]).MetresAway <= OnTheStreetWithinMetres)).ToList();
        Ways WaysFrom(IEnumerable<int> starts) => network.CheapestWaysFrom(starts, piece => network.Pieces[piece].LengthMetres);

        var ways = WaysFrom(hydrants);
        var toServe = fronts.ToList();
        while (toServe.Count > 0)
        {
            var farthest = toServe.MaxBy(front => ways.Costs[front]);
            if (ways.Costs[farthest] <= rule.LongestDistanceMetres && hydrants.Count >= rule.LeastHydrants) break;

            var fromThePlot = WaysFrom([farthest]);
            var nearest = whereOneMayStand.Where(fromThePlot.Reach).Select(node => (int?)node).MinBy(node => fromThePlot.Costs[node!.Value]);
            if (nearest is not { } place || hydrants.Contains(place))
            {
                toServe.Remove(farthest);
                continue;
            }

            hydrants.Add(place);
            ways = WaysFrom(hydrants);
        }

        var longest = fronts.Select(front => (double?)ways.Costs[front]).Max();
        return new([.. hydrants.Select(hydrant => network.Nodes[hydrant])], longest is { } metres && double.IsFinite(metres) ? metres : null);
    }

    private static List<PlanePoint> AlongTheStreets(IReadOnlyList<Street> streets, double spacingMetres)
    {
        List<PlanePoint> places = [];
        foreach (var line in streets.Select(street => new StreetLine(street)))
            for (var metres = spacingMetres / 2; metres <= line.LengthMetres; metres += spacingMetres)
            {
                var place = line.PointAt(metres);
                if (places.All(other => StreetLine.Distance(other, place) >= spacingMetres / 2)) places.Add(place);
            }

        return places;
    }
}
