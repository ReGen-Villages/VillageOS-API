using vos.Service.Phyllotaxis.Placement;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;

namespace vos.Service.Phyllotaxis.Services;

// PlotFor is none for land the study counts without an element, such as the utilities.
public sealed record FacilityPlot(Role Kind, string Words, VillageElement? PlotFor);

public sealed record HubFigures(double SquareMetres, long ParkingLevels, double ParkingFloorSquareMetres);

// What the study asks to stand round the drawn village. A figure that is not known yet asks for nothing.
public sealed record FacilityRequest(
    FacilitiesWanted Wanted, IReadOnlyDictionary<string, FacilityPlot> Plots, IReadOnlyList<HeldEntrance> Entrances, HubFigures? EachHub, bool NoEntranceHasAHub)
{
    private const double SquareMetresPerHectare = 10_000;

    private static readonly IReadOnlyList<(Role Kind, string Words, string LandHectares)> LandWithoutAnElement =
    [
        (PhyllotaxisRoles.WasteSortingYardPlot, "waste sorting yard", "wasteSortingYardLandHectares"),
        (PhyllotaxisRoles.UtilitiesPlot, "utilities", "utilitiesLandHectares"),
        (PhyllotaxisRoles.StormWaterBasinPlot, "storm water basin", "stormWaterBasinLandHectares"),
    ];

    public static FacilityRequest Of(
        PlacementReading reading, IReadOnlyDictionary<Guid, StudyInputs> figures, StudyInputs study, FacilityAssumptions assumptions, Point? downwind)
    {
        Dictionary<string, FacilityPlot> plots = [];
        List<TechnicalWanted> technical = [];
        foreach (var element in reading.TechnicalElements)
            if (figures[element.Id].NumberIfKnown("landHectares") is { } hectares and > 0.0)
                technical.Add(new(KeyOf(element, PhyllotaxisRoles.TechnicalPlot), hectares * SquareMetresPerHectare, PlaceOf(reading.Model, element.Id)));
        foreach (var (kind, words, landHectares) in LandWithoutAnElement)
            if (study.NumberIfKnown(landHectares) is { } hectares and > 0.0)
            {
                plots[kind.Word] = new(kind, words, null);
                technical.Add(new(
                    kind.Word, hectares * SquareMetresPerHectare, PlaceOf(reading.Model, reading.Model.Bound(kind)), IsOpenLand: kind == PhyllotaxisRoles.StormWaterBasinPlot));
            }

        var largestFoodBuildingHectares = study.Number("foodBuildingLargestPlotHectares");
        List<FoodBuildingWanted> foodBuildings = [];
        foreach (var element in reading.FoodBuildingElements)
            if (figures[element.Id].NumberIfKnown("landHectares") is { } hectares and > 0.0)
                foodBuildings.Add(new(
                    KeyOf(element, PhyllotaxisRoles.FoodBuildingPlot), Math.Min(hectares, largestFoodBuildingHectares) * SquareMetresPerHectare));

        List<GreenhousesWanted> greenhouses = [];
        foreach (var element in reading.GreenhouseElements)
            if (figures[element.Id].NumberIfKnown("greenhouseBays") is { } bays and > 0.0)
                greenhouses.Add(new(KeyOf(element, PhyllotaxisRoles.GreenhousePlot), (int)bays));

        IReadOnlyList<int> withAHub = [.. Enumerable.Range(0, reading.Entrances.Count).Where(position => reading.Entrances[position].HasAHub)];
        var wantsHubs = study.NumberIfKnown("mobilityHubs") is > 0.0;
        var eachHub = wantsHubs && withAHub.Count > 0 && study.NumberIfKnown("parkingFloorSquareMetres") is { } floor ? HubFor(study, floor / withAHub.Count) : null;

        return new FacilityRequest(
            new FacilitiesWanted(eachHub is null ? [] : withAHub, eachHub?.SquareMetres ?? 0, technical, foodBuildings, greenhouses, downwind, assumptions),
            plots, reading.Entrances, eachHub, wantsHubs && reading.Entrances.Count > 0 && withAHub.Count == 0);

        string KeyOf(HeldElement element, Role kind)
        {
            var key = element.Id.ToString();
            plots[key] = new(kind, $"{element.KindName} plot", new(element.Id, element.KindName));
            return key;
        }
    }

    private static HubFigures HubFor(StudyInputs study, double parkingFloorSquareMetres)
    {
        var levels = study.Number("mobilityHubParkingLevels");
        return new(parkingFloorSquareMetres / levels + study.Number("mobilityHubLandSquareMetres"), (long)levels, parkingFloorSquareMetres);
    }

    private static TechnicalPlace PlaceOf(StudyReading model, Guid facility) =>
        facility == model.Bound(PhyllotaxisRoles.StormWaterBasinPlot) ? TechnicalPlace.LowestGround
        : facility == model.Bound(PhyllotaxisRoles.WasteSortingYardPlot) || model.IsOfKind(facility, PhyllotaxisRoles.OdorousFacility) ? TechnicalPlace.Downwind
        : model.IsOfKind(facility, PhyllotaxisRoles.HighGroundFacility) ? TechnicalPlace.HighestGround
        : TechnicalPlace.BesideTheVillage;
}
