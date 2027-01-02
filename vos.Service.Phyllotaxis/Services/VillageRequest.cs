using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

// What the study asks the drawn village to hold, with the element that each kind of home and each service is a plot for.
public sealed record VillageRequest(VillageWanted Wanted, IReadOnlyDictionary<string, VillageElement> Elements)
{
    private const double SquareMetresPerHectare = 10_000;

    private sealed record Homes(string Key, double Wanted, double Plots, double PlotSquareMetres, double FootprintSquareMetresPerHome)
    {
        public int OnAPlot => Math.Max(1, (int)Math.Ceiling(Wanted / Plots));
        public double LandForEach => PlotSquareMetres / OnAPlot;
    }

    private sealed record Service(HeldElement Element, string Key, VillageZone Zone, int Plots, double SquareMetresEach, bool InEachNeighbourhood, bool PeopleLiveThere);

    public bool AsksForNothing => Wanted.Homes.Count == 0 && Wanted.Services.Count == 0 && Wanted.Beside.Count == 0;

    // Null while a figure of an element is unknown, or while homes have no plot to stand on.
    public static VillageRequest? Of(
        PlacementReading reading, IReadOnlyDictionary<Guid, StudyInputs> figures, StudyInputs study, ParkAssumptions parks, IReadOnlyList<Point> entrances)
    {
        if (study.NumberIfKnown("neighbourhoods") is not { } counted) return null;
        var neighbourhoods = (int)counted;

        List<Homes> homes = [];
        foreach (var element in reading.HomeElements)
        {
            if (figures[element.Id].NumberIfKnown("homes") is not { } wanted) return null;
            if (wanted <= 0) continue;
            if (figures[element.Id].NumberIfKnown("plots") is not { } plots || plots <= 0
                || figures[element.Id].NumberIfKnown("plotSquareMetres") is not { } plotSquareMetres
                || figures[element.Id].NumberIfKnown("footprintSquareMetresPerHome") is not { } footprintSquareMetresPerHome)
                return null;
            homes.Add(new(KeyOf(element), wanted, plots, plotSquareMetres, footprintSquareMetresPerHome));
        }

        List<Service> services = [];
        foreach (var element in reading.ServiceElements)
        {
            if (figures[element.Id].NumberIfKnown("plots") is not { } plots || figures[element.Id].NumberIfKnown("landHectares") is not { } landHectares) return null;
            if (plots <= 0 || landHectares <= 0) continue;
            services.Add(new(
                element, KeyOf(element), ZoneOf(reading, element), (int)plots, landHectares * SquareMetresPerHectare / plots,
                reading.NearestAmong(element.Id, PhyllotaxisRoles.HasLandBasis, PhyllotaxisRoles.BasesInEachNeighbourhood) is not null,
                reading.Model.IsOfKind(element.Id, PhyllotaxisRoles.LivedInService)));
        }

        double LandOf(string key) => services.Where(service => service.Key == key).Sum(service => service.Plots * service.SquareMetresEach);
        var buildings = services.Where(service => service.Key is not (ParksAndPlaygrounds.Park or ParksAndPlaygrounds.Playground))
            .OrderBy(service => service.InEachNeighbourhood).ThenByDescending(service => service.SquareMetresEach).ThenBy(service => service.Element.Name, StringComparer.Ordinal)
            .ToList();
        IEnumerable<ServiceWanted> In(VillageZone zone) => buildings.Where(service => service.Zone == zone).SelectMany(service => PlotsOf(service, neighbourhoods));

        // The largest buildings choose first, because they fit in the fewest places.
        IReadOnlyList<ServiceWanted> inside =
        [
            new(DrawnThings.VillageSquare, study.Number("villageSquareLandSquareMetres"), VillageZone.InTheCore, null),
            .. In(VillageZone.InTheCore),
            .. ParksAndPlaygrounds.InsideTheVillage(LandOf(ParksAndPlaygrounds.Park), LandOf(ParksAndPlaygrounds.Playground), neighbourhoods, parks),
            .. In(VillageZone.BesideTheCore),
        ];
        var school = buildings.FirstOrDefault(service => reading.Model.IsOfKind(service.Element.Id, PhyllotaxisRoles.School))?.Key;
        IReadOnlyList<BesideWanted> beside =
        [
            .. In(VillageZone.OutsideTheCore).Select(service => new BesideWanted(service, school)),
            new(ParksAndPlaygrounds.BesideTheVillage(LandOf(ParksAndPlaygrounds.Park), parks), null),
        ];

        var wholeHomes = InWholeHomes(homes);
        var asked = new VillageWanted(
            [.. homes.Select((kind, index) => (Kind: kind, Homes: wholeHomes[index])).Where(kind => kind.Homes > 0).OrderBy(kind => kind.Kind.LandForEach)
                .Select(kind => new HomesWanted(kind.Kind.Key, kind.Homes, kind.Kind.PlotSquareMetres, kind.Kind.OnAPlot)
                {
                    BuildingFootprintOnAPlotSquareMetres = kind.Kind.FootprintSquareMetresPerHome * kind.Kind.OnAPlot,
                })],
            [.. inside.Where(service => service.SquareMetres > 0)], [.. beside.Where(land => land.Wanted.SquareMetres > 0)], neighbourhoods, entrances);
        // The square alone is no village.
        if (homes.Count == 0 && services.Count == 0) asked = asked with { Services = [] };
        return new VillageRequest(asked, reading.HomeElements.Concat(reading.ServiceElements).ToDictionary(KeyOf, element => new VillageElement(element.Id, element.KindName)));

        string KeyOf(HeldElement element) =>
            reading.Model.IsOfKind(element.Id, PhyllotaxisRoles.Park) ? ParksAndPlaygrounds.Park
            : reading.Model.IsOfKind(element.Id, PhyllotaxisRoles.Playground) ? ParksAndPlaygrounds.Playground
            : element.Id.ToString();
    }

    // The neighbourhood round the middle has the main place of worship, so services that leave it out are counted from the last neighbourhood back.
    private static IEnumerable<ServiceWanted> PlotsOf(Service service, int neighbourhoods) =>
        Enumerable.Range(1, service.Plots).Select(number => new ServiceWanted(
            service.Key, service.SquareMetresEach, service.Zone, service.InEachNeighbourhood ? neighbourhoods - service.Plots + number : null,
            service.PeopleLiveThere));

    private static VillageZone ZoneOf(PlacementReading reading, HeldElement element)
    {
        var zone = reading.NearestAmong(element.Id, PhyllotaxisRoles.BelongsIn, PhyllotaxisRoles.Zones)
            ?? throw new NodeFailedException($"The model does not say where in the village '{element.Name}' belongs, so no village can be drawn.");
        return zone == PhyllotaxisRoles.InTheCore ? VillageZone.InTheCore
            : zone == PhyllotaxisRoles.BesideTheCore ? VillageZone.BesideTheCore
            : VillageZone.OutsideTheCore;
    }

    // The kinds with the largest parts are rounded up, so the total misses the homes needed by at most half a home.
    private static int[] InWholeHomes(IReadOnlyList<Homes> homes)
    {
        var whole = homes.Select(kind => (int)Math.Floor(kind.Wanted)).ToArray();
        var left = (int)Math.Round(homes.Sum(kind => kind.Wanted), MidpointRounding.AwayFromZero) - whole.Sum();
        foreach (var kind in Enumerable.Range(0, homes.Count).OrderByDescending(kind => homes[kind].Wanted - whole[kind]).ThenBy(kind => homes[kind].Key, StringComparer.Ordinal).Take(left))
            whole[kind]++;
        return whole;
    }
}
