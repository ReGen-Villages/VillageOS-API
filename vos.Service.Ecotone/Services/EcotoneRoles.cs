using vos.Service.Shared.Roles;

namespace vos.Service.Ecotone.Services;

public static class EcotoneRoles
{
    public static readonly Role VillageCore = Named("villageCore");
    public static readonly Role VillageStreet = Named("villageStreet");
    public static readonly Role HomePlot = Named("homePlot");
    public static readonly Role ServicePlot = Named("servicePlot");
    public static readonly Role MobilityHubPlot = Named("mobilityHubPlot");
    public static readonly Role TechnicalPlot = Named("technicalPlot");
    public static readonly Role StormWaterBasinPlot = Named("stormWaterBasinPlot");
    public static readonly Role GreenhousePlot = Named("greenhousePlot");
    public static readonly Role FoodBuildingPlot = Named("foodBuildingPlot");
    public static readonly Role ReservoirPlace = Named("reservoirPlace");
    public static readonly Role WindTurbinePlace = Named("windTurbinePlace");

    public static readonly Role Park = Named("park");
    public static readonly Role Playground = Named("playground");
    public static readonly Role EmergencyResponder = Named("emergencyResponder");
    public static readonly Role LivingMachine = Named("livingMachine");
    public static readonly Role SewerGridConnection = Named("sewerGridConnection");
    public static readonly Role GroundwaterWell = Named("groundwaterWell");
    public static readonly Role WindTurbines = Named("windTurbines");
    public static readonly Role ClimateSensors = Named("climateSensors");
    public static readonly Role WaterSensors = Named("waterSensors");
    public static readonly Role EnergyMeters = Named("energyMeters");
    public static readonly Role FarmSensors = Named("farmSensors");

    public static readonly Role FireHydrant = Named("fireHydrant");
    public static readonly Role SewerPipe = Named("sewerPipe");
    public static readonly Role SensorGateway = Named("sensorGateway");
    public static readonly Role SensorDevice = Named("sensorDevice");

    public static readonly Role WeatherStation = Named("weatherStation");
    public static readonly Role SoilMoistureSensor = Named("soilMoistureSensor");
    public static readonly Role IrrigationValveController = Named("irrigationValveController");
    public static readonly Role WellPumpController = Named("wellPumpController");
    public static readonly Role ReservoirLevelSensor = Named("reservoirLevelSensor");
    public static readonly Role TurbineMonitor = Named("turbineMonitor");

    public static readonly Role FireFlowTable = Named("fireFlowTable");
    public static readonly Role FireFlowStep = Named("fireFlowStep");
    public static readonly Role HydrantSpacingTable = Named("hydrantSpacingTable");
    public static readonly Role HydrantSpacingStep = Named("hydrantSpacingStep");
    public static readonly Role SewerPipeSizeTable = Named("sewerPipeSizeTable");
    public static readonly Role SewerPipeSize = Named("sewerPipeSize");

    public static readonly Role PlotFor = Named("plotFor");
    public static readonly Role StandsOn = Named("standsOn");
    public static readonly Role KeepsOffGroundOf = Named("keepsOffGroundOf");
    public static readonly Role DeviceKind = Named("deviceKind");
    public static readonly Role JoinsGateway = Named("joinsGateway");
    public static readonly Role NotReachedByFireEngines = Named("notReachedByFireEngines");

    public static readonly IReadOnlyList<Role> Plots =
        [HomePlot, ServicePlot, MobilityHubPlot, TechnicalPlot, GreenhousePlot, FoodBuildingPlot];

    public static readonly IReadOnlyList<Role> Elements =
        [LivingMachine, SewerGridConnection, GroundwaterWell, WindTurbines, ClimateSensors, WaterSensors, EnergyMeters, FarmSensors];

    public static readonly IReadOnlyList<Role> Drawn = [FireHydrant, SewerPipe, SensorGateway, SensorDevice];

    public static readonly IReadOnlyList<Role> Tables =
        [FireFlowTable, FireFlowStep, HydrantSpacingTable, HydrantSpacingStep, SewerPipeSizeTable, SewerPipeSize];

    public static readonly IReadOnlyList<Role> Relationships =
    [
        PlotFor, StandsOn, KeepsOffGroundOf, DeviceKind, JoinsGateway, NotReachedByFireEngines, LandIntakeRoles.AppliesIn, LandIntakeRoles.PlaceNesting,
    ];

    public static readonly IReadOnlyList<Role> All =
    [
        LandIntakeRoles.Parcel, LandIntakeRoles.Reservoir, LandIntakeRoles.VillageEntrance, VillageCore, VillageStreet, .. Plots, StormWaterBasinPlot,
        ReservoirPlace, WindTurbinePlace, Park, Playground, EmergencyResponder, .. Elements, .. Drawn, WeatherStation, SoilMoistureSensor,
        IrrigationValveController, WellPumpController, ReservoirLevelSensor, TurbineMonitor, .. Tables, .. Relationships,
    ];

    private static Role Named(string word) => new(word, RoleIdentity.Of(word));
}
