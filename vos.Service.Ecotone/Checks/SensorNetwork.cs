using vos.Service.Shared.Geometry;

namespace vos.Service.Ecotone.Checks;

public enum SensorKind { WeatherStation, SoilMoistureSensor, IrrigationValveController, WellPumpController, ReservoirLevelSensor, TurbineMonitor }

public readonly record struct SensorPlace(SensorKind Kind, PlanePoint Point);

public sealed record SensorDevice(SensorKind Kind, PlanePoint Point, int Gateway);

public sealed record SensorGateway(PlanePoint Point, bool StandsOnItsOwnMast, bool IsJoinedAlongTheStreets);

public sealed record SensorNetwork(IReadOnlyList<SensorDevice> Devices, IReadOnlyList<SensorGateway> Gateways, double CableMetres)
{
    public int DevicesWithoutAJoinedGateway => Devices.Count(device => !Gateways[device.Gateway].IsJoinedAlongTheStreets);

    // A gateway stands on a building with power where one is in reach of a device, and on a mast beside a device elsewhere.
    public static SensorNetwork Of(
        IReadOnlyList<SensorPlace> places, IReadOnlyList<PlanePoint> buildingsWithPower, IReadOnlyList<Street> streets, PlanePoint villageMiddle, double rangeMetres)
    {
        List<(PlanePoint Point, bool OwnMast)> gateways = [];
        var gatewayOf = new int[places.Count];
        var waiting = Enumerable.Range(0, places.Count).ToList();
        while (waiting.Count > 0)
        {
            var (building, reached) = MostInReach(buildingsWithPower, places, waiting, rangeMetres);
            var ownMast = reached.Count == 0;
            if (ownMast) (building, reached) = MostInReach([.. waiting.Select(device => places[device].Point)], places, waiting, rangeMetres);
            foreach (var device in reached) gatewayOf[device] = gateways.Count;
            gateways.Add((building, ownMast));
            waiting = [.. waiting.Except(reached)];
        }

        var (joined, cableMetres) = Cable([.. gateways.Select(gateway => gateway.Point)], streets, villageMiddle);
        return new(
            [.. places.Select((place, device) => new SensorDevice(place.Kind, place.Point, gatewayOf[device]))],
            [.. gateways.Select((gateway, index) => new SensorGateway(gateway.Point, gateway.OwnMast, joined[index]))],
            cableMetres);
    }

    private static (PlanePoint Point, IReadOnlyList<int> Reached) MostInReach(
        IReadOnlyList<PlanePoint> sites, IReadOnlyList<SensorPlace> places, IReadOnlyList<int> waiting, double rangeMetres)
    {
        (PlanePoint Point, IReadOnlyList<int> Reached) most = (default, []);
        foreach (var site in sites)
        {
            var reached = waiting.Where(device => StreetLine.Distance(site, places[device].Point) <= rangeMetres).ToList();
            if (reached.Count > most.Reached.Count) most = (site, reached);
        }

        return most;
    }

    // Each gateway runs straight to the nearest street and along the streets to the one nearest the village's middle. Gateways share the cable where their ways meet.
    private static (IReadOnlyList<bool> Joined, double Metres) Cable(IReadOnlyList<PlanePoint> gateways, IReadOnlyList<Street> streets, PlanePoint villageMiddle)
    {
        var network = StreetNetwork.Of(streets, [.. gateways.Append(villageMiddle).Select(point => (point, double.PositiveInfinity))]);
        if (network.Places[^1] is not { } middle) return ([.. gateways.Select(_ => false)], 0);

        var ways = network.CheapestWaysFrom([middle.Node], piece => network.Pieces[piece].LengthMetres);
        var joined = network.Places.Take(gateways.Count).Select(place => place is { } on && ways.Reach(on.Node)).ToList();
        HashSet<int> laid = [];
        var metres = 0d;
        for (var gateway = 0; gateway < gateways.Count; gateway++)
        {
            if (!joined[gateway]) continue;
            metres += network.Places[gateway]!.Value.MetresFromTheStreet;
            for (var node = network.Places[gateway]!.Value.Node; ways.LastPieces[node] is { } piece && laid.Add(piece); node = network.Pieces[piece].OtherEnd(node))
                metres += network.Pieces[piece].LengthMetres;
        }

        return (joined, metres);
    }
}
