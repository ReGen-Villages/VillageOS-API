using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public sealed record HydrantPlaces(IReadOnlyList<PlanePoint> Hydrants, double? LongestDistanceMetres)
{
    private const double OnTheStreetWithinMetres = 1;

    // One at every spacing along the streets, then one more before the plot that is farthest from any, until each plot is near enough.
    public static HydrantPlaces Of(
        IReadOnlyList<Street> streets, IReadOnlyList<PlanePoint> plots, double farthestPlotFromAStreetMetres, HydrantSpacingStep rule)
    {
        var alongTheStreets = AlongTheStreets(streets, rule.SpacingMetres);
        var network = StreetNetwork.Of(
            streets,
            [
                .. plots.Select(plot => (plot, farthestPlotFromAStreetMetres)),
                .. alongTheStreets.Select(hydrant => (hydrant, OnTheStreetWithinMetres)),
            ]);
        var fronts = network.Places.Take(plots.Count).OfType<PlaceInTheNetwork>().Select(place => place.Node).Distinct().ToList();
        var hydrants = network.Places.Skip(plots.Count).OfType<PlaceInTheNetwork>().Select(place => place.Node).Distinct().ToList();
        if (fronts.Count == 0) return new([.. hydrants.Select(hydrant => network.Nodes[hydrant])], null);

        while (true)
        {
            var ways = network.CheapestWaysFrom(hydrants, piece => network.Pieces[piece].LengthMetres);
            var farthest = fronts.MaxBy(front => ways.Costs[front]);
            var metres = ways.Costs[farthest];
            if (metres == 0 || (metres <= rule.LongestDistanceMetres && hydrants.Count >= rule.LeastHydrants))
                return new([.. hydrants.Select(hydrant => network.Nodes[hydrant])], metres);
            hydrants.Add(farthest);
        }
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
