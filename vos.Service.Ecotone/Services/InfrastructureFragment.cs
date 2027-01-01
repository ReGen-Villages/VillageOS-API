using vos.Service.Ecotone.Checks;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Ecotone.Services;

public static class InfrastructureFragment
{
    private const double SquareMetresPerHectare = 10_000;

    private static readonly IReadOnlyDictionary<SensorKind, (Role Kind, string Words)> DeviceKinds = new Dictionary<SensorKind, (Role, string)>
    {
        [SensorKind.WeatherStation] = (EcotoneRoles.WeatherStation, "weather station"),
        [SensorKind.SoilMoistureSensor] = (EcotoneRoles.SoilMoistureSensor, "soil moisture sensor"),
        [SensorKind.IrrigationValveController] = (EcotoneRoles.IrrigationValveController, "irrigation valve controller"),
        [SensorKind.WellPumpController] = (EcotoneRoles.WellPumpController, "well pump controller"),
        [SensorKind.ReservoirLevelSensor] = (EcotoneRoles.ReservoirLevelSensor, "reservoir level sensor"),
        [SensorKind.TurbineMonitor] = (EcotoneRoles.TurbineMonitor, "turbine monitor"),
    };

    public static object Of(InfrastructureReading village, InfrastructureResults results, ModelTimeReading modelNow)
    {
        var fragment = new StudyFragment(village.Model);
        // Without a village the time is taken back, so the checks are open again.
        fragment.State("infrastructureCheckedAt", WrittenValue.Instant(village.IsDrawn ? modelNow.Now.UtcDateTime : null));
        foreach (var (property, value) in FiguresOf(village, results)) fragment.State(property, value);

        IReadOnlyList<PlanePoint> hydrants = results.Hydrants?.Hydrants ?? [];
        fragment.HoldOnly(
            [EcotoneRoles.FireHydrant],
            [.. hydrants.Select((point, index) => new NumberedThing(EcotoneRoles.FireHydrant, index + 1, $"fire hydrant {index + 1}", At(village, point)))]);
        fragment.HoldOnly(
            [EcotoneRoles.SewerPipe],
            [.. (results.Sewer?.Pipes ?? []).Select((pipe, index) => new NumberedThing(EcotoneRoles.SewerPipe, index + 1, $"sewer pipe {index + 1}", ValuesOf(village, pipe)))]);
        HoldSensors(fragment, village, results.Sensors);

        fragment.RelateOnlyTo(
            village.Model.Study.Id, EcotoneRoles.NotReachedByFireEngines, (results.Routes?.PlotsNotReached ?? []).Select(plot => village.Homes[plot].Id));
        fragment.RelateOnlyTo(village.Model.Study.Id, EcotoneRoles.UsesTable, village.TablesRead);
        return fragment.Written("infrastructure checked");
    }

    private static void HoldSensors(StudyFragment fragment, InfrastructureReading village, SensorNetwork? sensors)
    {
        var gateways = fragment.HoldOnly(
            [EcotoneRoles.SensorGateway],
            [
                .. (sensors?.Gateways ?? []).Select((gateway, index) => new NumberedThing(
                    EcotoneRoles.SensorGateway, index + 1, $"sensor gateway {index + 1}",
                    new Dictionary<string, WrittenValue>(At(village, gateway.Point)) { ["standsOnItsOwnMast"] = WrittenValue.Mark(gateway.StandsOnItsOwnMast) })),
            ]);

        var devices = (sensors?.Devices ?? []).GroupBy(device => device.Kind)
            .SelectMany(ofOneKind => ofOneKind.Select((device, index) => (Device: device, Number: index + 1))).ToList();
        var held = fragment.HoldOnly(
            [EcotoneRoles.SensorDevice],
            [
                .. devices.Select(one => new NumberedThing(
                    EcotoneRoles.SensorDevice, one.Number, $"{DeviceKinds[one.Device.Kind].Words} {one.Number}", At(village, one.Device.Point),
                    (EcotoneRoles.DeviceKind, village.Model.Bound(DeviceKinds[one.Device.Kind].Kind)))),
            ]);
        for (var device = 0; device < held.Count; device++)
            fragment.RelateOnlyTo(held[device], EcotoneRoles.JoinsGateway, [gateways[devices[device].Device.Gateway]]);
    }

    private static IEnumerable<(string Property, WrittenValue Value)> FiguresOf(InfrastructureReading village, InfrastructureResults results)
    {
        var routes = results.Routes;
        yield return ("homesReachedByFireEngines", WrittenValue.Whole(routes?.HomesReached));
        yield return ("meanRouteFromAnEntranceMetres", WrittenValue.Decimal(routes?.MeanRouteMetres));
        yield return ("longestRouteFromAnEntranceMetres", WrittenValue.Decimal(routes?.LongestRouteMetres));
        yield return ("longestRouteFromTheFireStationMetres", WrittenValue.Decimal(routes?.LongestDriveFromTheStationMetres));
        yield return ("homesBehindOneStreet", WrittenValue.Whole(results.DeadEndLimitIsKnown ? routes?.HomesBehindOneStreet : null));
        yield return ("homesInAShortDeadEnd", WrittenValue.Whole(results.DeadEndLimitIsKnown ? routes?.HomesInAShortDeadEnd : null));
        yield return ("homesDependingOnOneEntrance", WrittenValue.Whole(routes?.HomesThatDependOnOneEntrance));
        yield return ("longestDeadEndMetres", WrittenValue.Decimal(routes?.LongestDeadEndMetres));
        yield return ("entrancesJoinedToTheStreets", WrittenValue.Whole(routes?.EntrancesJoined));
        yield return ("homesCutOffByTheStorm", WrittenValue.Whole(results.StormIsKnown ? routes?.HomesCutOffByTheStorm : null));
        yield return ("streetToRaiseAboveTheStormMetres", WrittenValue.Decimal(results.StormIsKnown ? routes?.StreetToRaiseMetres : null));
        yield return ("longestReachFromAStreetMetres", WrittenValue.Decimal(routes?.LongestReachFromAStreetMetres));

        yield return ("fireFlowLitresPerSecond", WrittenValue.Decimal(results.FireWater?.LitresPerSecond));
        yield return ("fireFlowHours", WrittenValue.Decimal(results.FireWater?.Hours));
        yield return ("buildingsWithoutAKnownFloorArea", WrittenValue.Whole(results.FireWater?.BuildingsWithoutAKnownArea));
        yield return ("hydrantSpacingMetres", WrittenValue.Decimal(results.Spacing?.SpacingMetres));
        yield return ("longestDistanceToAHydrantMetres", WrittenValue.Decimal(results.Hydrants?.LongestDistanceMetres));

        yield return ("homesNotJoinedToTheSewer", WrittenValue.Whole(results.Sewer?.HomesNotJoined));
        yield return ("sewerManholes", WrittenValue.Whole(results.Sewer?.Manholes));
        yield return ("sensorCableMetres", WrittenValue.Decimal(results.Sensors?.CableMetres));
        yield return ("sensorDevicesWithoutAGateway", WrittenValue.Whole(results.Sensors?.DevicesWithoutAJoinedGateway));
        yield return ("sensorPlacesWithoutFreeGround", WrittenValue.Whole(results.SensorPlacesWithoutFreeGround));
        yield return ("skySeenFromTheStreetsShare", WrittenValue.Decimal(results.SkySeenShare));

        yield return ("wildfireRing", results.WildfireRing is { } ring
            ? WrittenValue.Shape("Polygon", new[] { ring.Shape.Outer }.Concat(ring.Shape.Holes).Select(corners => Positions(village, [.. corners, corners[0]])).ToArray())
            : WrittenValue.NoShape);
        yield return ("wildfireRingHectares", WrittenValue.Decimal(results.WildfireRing?.SquareMetres / SquareMetresPerHectare));
        yield return ("wildfireRingOutsideTheSiteHectares", WrittenValue.Decimal(results.WildfireRing?.SquareMetresOutsideTheSite / SquareMetresPerHectare));
    }

    private static Dictionary<string, WrittenValue> ValuesOf(InfrastructureReading village, SewerPipe pipe) => new()
    {
        ["line"] = WrittenValue.Shape("LineString", Positions(village, pipe.Line)),
        ["lengthMetres"] = WrittenValue.Decimal(pipe.LengthMetres),
        ["diameterMillimetres"] = WrittenValue.Decimal(pipe.DiameterMillimetres),
        ["gradientPercent"] = WrittenValue.Decimal(pipe.GradientPercent),
        ["startDepthMetres"] = WrittenValue.Decimal(pipe.StartDepthMetres),
        ["endDepthMetres"] = WrittenValue.Decimal(pipe.EndDepthMetres),
        ["deepestMetres"] = WrittenValue.Decimal(pipe.DeepestMetres),
        ["peakFlowLitresPerSecond"] = WrittenValue.Decimal(pipe.PeakFlowLitresPerSecond),
        ["needsAPumpAtItsEnd"] = WrittenValue.Mark(pipe.NeedsAPumpAtItsEnd),
        ["carriesItsPeakFlow"] = WrittenValue.Mark(pipe.CarriesItsPeakFlow),
    };

    private static Dictionary<string, WrittenValue> At(InfrastructureReading village, PlanePoint point)
    {
        var position = village.PositionOf(point);
        return new() { ["latitude"] = WrittenValue.Decimal(position.Latitude), ["longitude"] = WrittenValue.Decimal(position.Longitude) };
    }

    private static double[][] Positions(InfrastructureReading village, IReadOnlyList<PlanePoint> points) =>
        [.. points.Select(village.PositionOf).Select(position => new[] { position.Longitude, position.Latitude })];
}
