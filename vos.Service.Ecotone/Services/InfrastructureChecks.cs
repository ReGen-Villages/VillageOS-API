using vos.Service.Ecotone.Checks;
using vos.Service.Shared;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;

namespace vos.Service.Ecotone.Services;

// Null for each check that an input is missing for.
public sealed record InfrastructureResults(
    EmergencyRoutes? Routes, bool StormIsKnown, bool DeadEndLimitIsKnown, FireWater? FireWater, HydrantSpacingStep? Spacing, HydrantPlaces? Hydrants,
    GravitySewer? Sewer, SensorNetwork? Sensors, int? SensorPlacesWithoutFreeGround, double? SkySeenShare, WildfireRing? WildfireRing)
{
    public static InfrastructureResults None { get; } = new(null, false, false, null, null, null, null, null, null, null, null);
}

public sealed class InfrastructureChecks
{
    private const double SquareMetresPerHectare = 10_000;

    private readonly InfrastructureReading _village;
    private readonly StudyInputs _study;
    private readonly IReadOnlyDictionary<Guid, StudyInputs> _figures;
    private readonly double _farthestHomeFromAStreet;
    private readonly double _farthestEntranceFromAStreet;

    private InfrastructureChecks(InfrastructureReading village, StudyInputs study, IReadOnlyDictionary<Guid, StudyInputs> figures)
    {
        (_village, _study, _figures) = (village, study, figures);
        _farthestHomeFromAStreet = study.Number("farthestHomeFromAStreetMetres");
        _farthestEntranceFromAStreet = study.Number("farthestEntranceFromAStreetMetres");
    }

    public static InfrastructureResults WorkOut(InfrastructureReading village, StudyInputs study, IReadOnlyDictionary<Guid, StudyInputs> figures) =>
        village.IsDrawn ? new InfrastructureChecks(village, study, figures).WorkOut() : InfrastructureResults.None;

    private InfrastructureResults WorkOut()
    {
        var (fireWater, spacing, hydrants) = FireWaterAndHydrants();
        var (sensors, withoutFreeGround) = Sensors();
        return new(
            Routes(), _village.Surface?.KnowsTheStorm == true, _study.NumberIfKnown("longestDeadEndWithoutTurnaroundMetres") is not null,
            fireWater, spacing, hydrants, Sewer(), sensors, withoutFreeGround, SkySeen(), Ring());
    }

    // The lane is as wide as the rule asks for, or wider where a person states so.
    private EmergencyRoutes? Routes()
    {
        double?[] lanes = [_study.NumberIfKnown("statedEmergencyClearLaneWidthMetres"), _study.NumberIfKnown("narrowestFireLaneMetres")];
        if (_village.Entrances.Count == 0 || lanes.Max() is not { } laneMetres) return null;

        return EmergencyRoutes.Of(
            _village.Streets, _village.Entrances,
            [.. _village.Homes.Select(plot => new HomesOnAPlot(plot.Ground.Middle, (BuildingOn(plot) ?? plot.Ground).Corners, (int)plot.Homes))],
            _village.PlotFor(EcotoneRoles.EmergencyResponder), point => _village.Surface?.IsUnderWater(point) == true,
            new(laneMetres, _farthestHomeFromAStreet, _farthestEntranceFromAStreet, _study.NumberIfKnown("longestDeadEndWithoutTurnaroundMetres") ?? 0));
    }

    private (FireWater, HydrantSpacingStep?, HydrantPlaces?) FireWaterAndHydrants()
    {
        var table = _village.FireFlow;
        var rules = table is not null && _study.MarkIfKnown("buildingsOtherThanHomesHaveSprinklers") is { } sprinklers
            ? new FireFlowRules(table.SmallHome, table.OtherBuildings, sprinklers, table.ShareOfTheFlowWithSprinklers, table.LeastFlowWithSprinklersLitresPerSecond)
            : null;
        var water = FireWater.Of(
            [
                .. _village.Homes.Select(plot => new BuildingToProtect(
                    plot.Homes <= table?.MostHomesOfAHome, FigureOf(plot.Element, "grossFloorAreaSquareMetresPerHome") * plot.Homes)),
                .. _village.BuildingsBesideHomes.Select(_ => new BuildingToProtect(false, null)),
            ],
            rules);
        if (FireWater.SpacingFor(water.LitresPerSecond, _village.HydrantSpacing) is not { } spacing) return (water, null, null);

        var narrowestStreet = Math.Max(_study.Number("streetInsideBlocksWidthMetres"), _study.NumberIfKnown("narrowestFireLaneAtHydrantsMetres") ?? 0);
        var buildings = _village.Homes.Concat(_village.BuildingsBesideHomes).Select(plot => plot.Ground.Middle).ToList();
        return (water, spacing, HydrantPlaces.Of(_village.Streets, buildings, _farthestHomeFromAStreet, narrowestStreet, spacing));
    }

    private GravitySewer? Sewer()
    {
        if (_village.Surface is not { } surface || _village.SewerPipeSizes.Count == 0 || SewerEnd(surface) is not { } end
            || _study.NumberIfKnown("householdSize") is not { } peopleInAHome) return null;

        return GravitySewer.Of(
            _village.Streets, [.. _village.Homes.Select(plot => new SewagePlace(plot.Ground.Middle, (int)plot.Homes, plot.Homes * peopleInAHome))], end,
            surface.HeightAt, _village.SewerPipeSizes,
            new(
                SewageLitresPerPersonPerDay: _study.Number("domesticWaterLitresPerResidentPerDay") * _study.Number("sewageShareOfDomesticWater"),
                Roughness: _study.Number("sewerPipeManningRoughness"),
                LeastCoverMetres: _study.Number("leastSewerCoverMetres"),
                GreatestDepthMetres: _study.Number("deepestSewerInvertMetres"),
                GreatestVelocityMetresPerSecond: _study.Number("greatestSewerVelocityMetresPerSecond"),
                GreatestFillingShare: _study.Number("greatestSewerFillingPercent") / 100,
                ManholeSpacingMetres: _study.Number("sewerManholeSpacingMetres"),
                PeakFactorOfASmallVillage: _study.Number("sewerPeakFactorOfASmallVillage"),
                MostPeopleOfASmallVillage: _study.Number("mostPeopleOfASmallVillageForTheSewerPeak"),
                PeakFactorForOneThousandPeople: _study.Number("sewerPeakFactorForOneThousandPeople"),
                PeakFactorExponent: _study.Number("sewerPeakFactorExponent"),
                FarthestPlaceFromAStreetMetres: _farthestHomeFromAStreet));
    }

    // On a street: before the village's own plant where one is drawn, and at the lowest entrance where the public sewer takes the water.
    private PlanePoint? SewerEnd(SiteSurface surface)
    {
        if (_village.PlotFor(EcotoneRoles.LivingMachine) is { } plant) return OnTheNearestStreet(plant, double.PositiveInfinity);
        if (IsIncluded(EcotoneRoles.SewerGridConnection) != true) return null;
        return _village.Entrances.Select(entrance => OnTheNearestStreet(entrance, _farthestEntranceFromAStreet)).OfType<PlanePoint>()
            .Where(entrance => surface.HeightAt(entrance) is not null).OrderBy(entrance => surface.HeightAt(entrance))
            .Select(entrance => (PlanePoint?)entrance).FirstOrDefault();
    }

    private PlanePoint? OnTheNearestStreet(PlanePoint point, double farthestMetres)
    {
        var lines = _village.Streets.Select(street => new StreetLine(street)).Where(line => line.LengthMetres > 0).ToList();
        if (lines.Count == 0) return null;
        var nearest = lines.Select(line => line.NearestTo(point)).MinBy(place => place.MetresAway);
        return nearest.MetresAway <= farthestMetres ? nearest.Point : null;
    }

    private (SensorNetwork?, int?) Sensors()
    {
        if (_village.VillageMiddle is not { } middle || _village.Border is null
            || IsIncluded(EcotoneRoles.ClimateSensors) is not { } climate || IsIncluded(EcotoneRoles.WaterSensors) is not { } water
            || IsIncluded(EcotoneRoles.EnergyMeters) is not { } energy || IsIncluded(EcotoneRoles.FarmSensors) is not { } farm
            || IsIncluded(EcotoneRoles.WindTurbines) is not { } turbines
            || (water ? FigureOf(_village.ElementOf(EcotoneRoles.GroundwaterWell), "wells") : 0) is not { } wells
            || (farm ? _study.NumberIfKnown("productiveFootprintHectares") : 0) is not { } foodHectares
            || (farm ? _study.NumberIfKnown("landWateredLikeOpenFieldHectares") : 0) is not { } wateredHectares
            || _study.NumberIfKnown("builtLandWithGreenhousesRadiusMetres") is not { } villageRadius
            || _study.NumberIfKnown("productiveFootprintHectares") is not { } openHectares) return (null, null);

        var openGround = new GroundRound(middle, villageRadius, Math.Sqrt(villageRadius * villageRadius + openHectares * SquareMetresPerHectare / Math.PI));
        var spread = new (SensorKind Kind, int Count)[]
        {
            (SensorKind.SoilMoistureSensor, Rounded(foodHectares / _study.Number("hectaresPerSoilSensorNode"))),
            (SensorKind.IrrigationValveController, Rounded(wateredHectares / _study.Number("hectaresPerIrrigationValve"))),
            (SensorKind.WellPumpController, (int)Math.Ceiling(wells / _study.Number("wellsPerPumpController"))),
        };
        var isFree = FreeGround(_village.Border);
        var onOpenGround = spread.SelectMany(devices => SensorPlaces.SpreadOver(openGround, devices.Count, isFree).Select(point => new SensorPlace(devices.Kind, point))).ToList();

        List<SensorPlace> places = [];
        if (climate)
            places.AddRange(SensorPlaces.AlongTheStreets(_village.Streets, middle, _study.Number("streetWeatherStationSpacingMetres"))
                .Select(point => new SensorPlace(SensorKind.WeatherStation, point)));
        if (water) places.AddRange(_village.ReservoirPlaces.Select(point => new SensorPlace(SensorKind.ReservoirLevelSensor, point)));
        if (energy && turbines) places.AddRange(_village.WindTurbinePlaces.Select(point => new SensorPlace(SensorKind.TurbineMonitor, point)));
        places.AddRange(onOpenGround);

        return (
            SensorNetwork.Of(
                places, [.. _village.BuildingsBesideHomes.Concat(_village.Homes).Select(plot => plot.Ground.Middle)], _village.Streets, middle,
                _study.Number("gatewayRadioRangeMetres")),
            spread.Sum(devices => devices.Count) - onOpenGround.Count);
    }

    private Func<PlanePoint, bool> FreeGround(PlanePolygon border)
    {
        var site = new PlaneShape([border]);
        var streets = _village.Streets.Select(street => new StreetLine(street)).Where(line => line.LengthMetres > 0).ToList();
        return point => site.Encloses(point) && !_village.AllPlots.Any(plot => plot.Ground.Encloses(point, 0))
            && !streets.Any(street => street.NearestTo(point).MetresAway <= street.WidthMetres / 2);
    }

    // The plots of services are left out, because the model states no levels for them.
    private double? SkySeen()
    {
        var levelMetres = _study.Number("fireFlowLevelHeightMetres");
        var buildings = _village.Homes.Select(plot => (Ground: BuildingOn(plot), Levels: FigureOf(plot.Element, "fullLevels"))).ToList();
        return buildings.Count == 0 || buildings.Any(building => building.Ground is null || building.Levels is null)
            ? null
            : SkyView.ShareSeenFromTheStreets(
                _village.Streets, [.. buildings.Select(building => new Building(building.Ground!.Corners, building.Levels!.Value * levelMetres))]);
    }

    private WildfireRing? Ring() =>
        _village.Border is { } site && _study.NumberIfKnown("wildfireRingMetres") is { } metres
            ? WildfireRing.Of([.. _village.AllPlots.SelectMany(plot => plot.Ground.Corners)], metres, site)
            : null;

    private PlaneRectangle? BuildingOn(DrawnPlot plot) =>
        FigureOf(plot.Element, "footprintSquareMetresPerHome") is { } footprint ? plot.Ground.ShrunkTo(footprint * plot.Homes) : null;

    private double? FigureOf(Guid? element, string name) =>
        element is { } id && _figures.TryGetValue(id, out var figures) ? figures.NumberIfKnown(name) : null;

    // Null while the study holds the element and its choice is not known yet.
    private bool? IsIncluded(Role kind)
    {
        if (_village.ElementOf(kind) is not { } element) return false;
        return FigureOf(element, "included") is { } included ? included > 0 : null;
    }

    private static int Rounded(double count) => (int)Math.Round(count, MidpointRounding.AwayFromZero);
}
