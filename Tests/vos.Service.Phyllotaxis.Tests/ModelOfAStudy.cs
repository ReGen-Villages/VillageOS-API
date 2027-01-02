using System.Net;
using System.Text;
using System.Text.Json;
using vos.Service.Phyllotaxis.Placement;
using vos.Service.Phyllotaxis.Services;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Phyllotaxis.Tests;

// A model that answers the step's reads and keeps what it writes. The site is a square of 21 by 21 grid points, 50 m apart,
// that rises 0.6 m a column to the east, with its border 25 m outside the outer points.
public sealed class ModelOfAStudy
{
    public const int GridPoints = 21;
    public const double CellMetres = 50;
    public const double LatitudeStep = 0.00045;
    public const double LongitudeStep = 0.00066;
    public const double OriginLatitude = 47;
    public const double OriginLongitude = 8;

    public static readonly DateTimeOffset Now = new(2027, 9, 20, 8, 0, 0, TimeSpan.Zero);

    private static readonly Guid Binds = Guid.NewGuid();
    private static readonly Guid Is = Guid.NewGuid();

    private readonly Dictionary<Guid, SnapshotThing> _things = [];
    private readonly HashSet<RelationshipEnds> _relationships = [];
    private readonly Dictionary<Role, Guid> _bound = [];

    public ModelOfAStudy(int reservoirs = 1)
    {
        Put(Binds, RoleBindings.BindsPredicateName);
        Put(Is, "is");
        foreach (var role in new[]
                 {
                     LandIntakeRoles.SiteStudy, LandIntakeRoles.StudiedSite, LandIntakeRoles.Parcel, LandIntakeRoles.SiteLayerFeature,
                     LandIntakeRoles.OfLayerKind, LandIntakeRoles.Reservoir, LandIntakeRoles.VillageEntrance, PlatformRoles.Holding,
                 }.Concat(PlacementReading.RolesOfZones).Concat(PhyllotaxisRoles.Places).Concat(PhyllotaxisRoles.Relationships).Concat(PhyllotaxisRoles.Reasons)
                 .Concat(PhyllotaxisRoles.GroundNotLookedAt).Concat(PhyllotaxisRoles.Drawn).Concat(PhyllotaxisRoles.Elements)
                 .Concat(PhyllotaxisRoles.Zones).Concat(PhyllotaxisRoles.BasesInEachNeighbourhood).Concat(PhyllotaxisRoles.StreetLayouts)
                 .Concat(PhyllotaxisRoles.PlacingOrders).Concat(PhyllotaxisRoles.PlacingOrdersBesideTheVillage))
        {
            _bound[role] = Guid.NewGuid();
            Put(role.Id, role.Word);
            Put(_bound[role], role.Word);
            Relate(role.Id, Binds, _bound[role]);
        }

        FlowPath = Put(Guid.NewGuid(), "FlowPath", ("gridCode", 2));
        SewerLine = Put(Guid.NewGuid(), "SewerLine");
        Relate(Bound(LandIntakeRoles.SiteStudy), Bound(PhyllotaxisRoles.KeepsOffGroundOf), FlowPath);
        var zones = Put(Guid.NewGuid(), "groundwaterProtectionZones");
        GroundwaterZoneA = LayerKindKeptOff("GroundwaterZoneA", zones);
        GroundwaterZoneB = LayerKindKeptOff("GroundwaterZoneB", zones);
        ProtectedArea = LayerKindKeptOff("ProtectedOrSensitiveArea", Put(Guid.NewGuid(), "protectedAreas"));
        Brook = LayerKindKeptOff("BrookOrWadi", Put(Guid.NewGuid(), "brooks"));

        foreach (var service in new[] { PhyllotaxisRoles.Park, PhyllotaxisRoles.Playground, PhyllotaxisRoles.School })
            Relate(Bound(service), Is, Bound(PhyllotaxisRoles.ServiceElement));
        foreach (var plot in new[] { PhyllotaxisRoles.WasteSortingYardPlot, PhyllotaxisRoles.UtilitiesPlot, PhyllotaxisRoles.StormWaterBasinPlot })
            Relate(Bound(plot), Is, Bound(PhyllotaxisRoles.TechnicalPlot));
        Write(Bound(LandIntakeRoles.VillageEntrance), LandIntakeRoles.VillageEntrance.Word, "mobilityHubs", 1);
        Relate(Bound(LandIntakeRoles.SiteStudy), Bound(PhyllotaxisRoles.HasStreetLayout), Bound(PhyllotaxisRoles.GridOfBlocks));
        Relate(Bound(LandIntakeRoles.SiteStudy), Bound(PhyllotaxisRoles.HasPlacingOrder), Bound(PhyllotaxisRoles.ReservoirsFirst));

        Study = Put(Guid.NewGuid(), "Willow Bend Site Study");
        Site = Put(Guid.NewGuid(), "Willow Bend");
        Relate(Study, Is, Bound(LandIntakeRoles.SiteStudy));
        Relate(Study, Bound(LandIntakeRoles.StudiedSite), Site);
        Hold(Site, LandIntakeRoles.Parcel, Put(Guid.NewGuid(), "parcel", ("boundary", Polygon(-25, -25, 1025, 1025))));
        Reservoirs = [.. Enumerable.Range(1, reservoirs).Select(number => Hold(Study, LandIntakeRoles.Reservoir, Put(Guid.NewGuid(), $"reservoir {number}")))];

        SetGrid("terrainHeightGrid", (column, _) => 0.6 * column);
        SetGrid("terrainSlopeGrid", (_, _) => 1);
        SetGrid("drainageAreaGrid", (column, _) => 0.25 * (column == 0 ? GridPoints : 1));
        SetGrid("runoffClassOneInHundredBuiltOverGrid", (_, _) => 0);
        SetGrid("standingWaterOneInHundredBuiltOverGrid", (_, _) => 0);
    }

    public Guid Study { get; }
    public Guid Site { get; }
    public Guid FlowPath { get; }
    public Guid GroundwaterZoneA { get; }
    public Guid GroundwaterZoneB { get; }
    public Guid ProtectedArea { get; }
    public Guid Brook { get; }
    public Guid SewerLine { get; }
    public IReadOnlyList<Guid> Reservoirs { get; }

    public bool AnswersTheModelClock { get; set; } = true;
    public DateTimeOffset ModelTime { get; set; } = Now;
    public HttpStatusCode FragmentStatus { get; set; } = HttpStatusCode.OK;
    public List<string> Asked { get; } = [];
    public List<JsonElement> Fragments { get; } = [];

    // The formulas and assumptions the study answers with. The built circle is 100 m and a reservoir 40 m in radius.
    public Dictionary<string, double?> Inputs { get; } = new()
    {
        ["builtLandRadiusMetres"] = 100,
        ["villageCoreRadiusMetres"] = 50,
        ["builtLandWithGreenhousesRadiusMetres"] = 120,
        ["reservoirsSurfaceSquareMetres"] = Math.PI * 40 * 40,
        ["reservoirs"] = 1,
        ["prevailingWindFromDegrees"] = 225,
        ["floodHazardDepthMetres"] = 0.3,
        ["watercourseSetbackMetres"] = 50,
        ["wasteFacilityShortestDistanceFromHomesMetres"] = 300,
        ["windTurbinePlacesShown"] = 3,
        ["windTurbineRotorDiameterMetres"] = 116,
        ["windTurbineSpacingRotorDiameters"] = 4,
        ["windTurbineSteepestSlopePercent"] = 15,
        ["windTurbineToBuiltLandMetres"] = 60,
        ["windTurbineToWorkplacesMetres"] = 0,
        ["windTurbineToReservoirMetres"] = 60,
        ["windTurbineToParcelEdgeMetres"] = 0,
        ["energyPlaceSmallestSpacingMetres"] = 400,
        ["reservoirPlaceDrainageWeight"] = 0.25,
        ["reservoirPlaceLowGroundWeight"] = 0.75,
        ["reservoirPlaceGentleSlopePercent"] = 5,
        ["reservoirPlaceSteepestSlopePercent"] = 10,
        ["reservoirPlaceAtBorderFactor"] = 0.8,
        ["reservoirPlaceLeastReliefMetres"] = 1,
        ["reservoirPlacesCompared"] = 60,
        ["reservoirPlaceComparedSpacingMetres"] = 150,
        ["reservoirPlaceComparedSpacingGridPoints"] = 3,
        ["reservoirSmallestGapMetres"] = 50,
        ["reservoirToBuiltLandMetres"] = 30,
        ["reservoirPlacesShown"] = 3,
        ["reservoirPlacePullInStepShare"] = 0.05,
        ["reservoirPlacePullInLeastShare"] = 0.2,
        ["reservoirPlaceScanStepMetres"] = 40,
        ["steepestVillageGroundSlopePercent"] = 5,
        ["steepestRampSlopePercent"] = 8.33,
        ["mostVillageGroundSteeperThanARampSharePercent"] = 10,
        ["villageCoreFlatnessSlopePercent"] = 3,
        ["villageCoreFlowPathPenalty"] = 0.6,
        ["villageCoreBelowReservoirMetres"] = 10,
        ["villageCoreBelowReservoirLeastFactor"] = 0.4,
        ["villageCoreFromMiddlePenalty"] = 0.5,
        ["villageCoreOnReservoirFactor"] = 0.3,
        ["villageCoreUnreachableGroundFactor"] = 0.001,
        ["villageCoreFitExponent"] = 2,
        ["wastePlantBearingFromDownwindDegrees"] = -12,
        ["wastePlantToGreenhousesMetres"] = 30,
        ["neighbourhoods"] = 1,
        ["villageSquareLandSquareMetres"] = 0,
        ["leastShareOfTheDiagonalBetweenEntrances"] = 0.5,
        ["smallestBlockSideMetres"] = 100,
        ["longestBlockSideMetres"] = 100,
        ["blockSideSearchStepMetres"] = 10,
        ["longestWalkToAMosqueOrSoukMetres"] = 400,
        ["streetInsideBlocksWidthMetres"] = 10,
        ["streetBetweenNeighbourhoodsWidthMetres"] = 15,
        ["minimumStreetWidthEveryHomeFrontsMetres"] = 8,
        ["plotDepthToWidthRatio"] = 2,
        ["streetOverGroundKeptClearCostFactor"] = 40,
        ["blockMostlyInsideBorderShare"] = 0.3,
        ["blockLeastInsideBorderShare"] = 0.05,
        ["blockMostlyClearGroundKeptClearShare"] = 0.25,
        ["blockMostGroundKeptClearShare"] = 0.6,
        ["denserHomesNearerTheMiddleWeight"] = 0.2,
        ["shortestStreetBehindHomesMetres"] = 30,
        ["parkLandInsideTheVillageShare"] = 0.7,
        ["playgroundsForEachNeighbourhood"] = 3,
        ["streetsFollowContoursFromSlopePercent"] = 5,
        ["contourStreetMostShiftMetres"] = 50,
        ["contourStreetSampleStepMetres"] = 30,
        ["contourStreetSmoothingPasses"] = 6,
        ["contourStreetEaseOutMetres"] = 160,
        ["mobilityHubParkingLevels"] = 3,
        ["mobilityHubLandSquareMetres"] = 1000,
        ["mobilityHubFarthestFromItsEntranceMetres"] = 320,
        ["mobilityHubLongestSideMetres"] = 130,
        ["accessLaneWidthMetres"] = 8,
        ["technicalPlotFarthestFromTheVillageMetres"] = 900,
        ["stormWaterBasinFarthestFromTheVillageMetres"] = 400,
        ["foodBuildingLargestPlotHectares"] = 2,
        ["greenhouseBayWidthMetres"] = 32,
        ["greenhouseBayLengthMetres"] = 96,
        ["greenhouseLandUnderBaysShare"] = 0.75,
    };

    // What the study answers for each of its elements, as the server works it out.
    public Dictionary<Guid, Dictionary<string, double?>> Figures { get; } = [];

    public Guid Bound(Role role) => _bound[role];

    public SnapshotThing Thing(Guid id) => _things[id];

    public IReadOnlyList<Guid> Along(Guid subject, Role predicate) =>
        [.. _relationships.Where(edge => edge.Subject == subject && edge.Predicate == Bound(predicate)).Select(edge => edge.Target)];

    public IReadOnlyList<PlaceHeld> Places(Role kind) =>
    [
        .. Along(Study, PlatformRoles.Holding).Where(id => _relationships.Contains(new RelationshipEnds(id, Is, Bound(kind))))
            .Select(id => PlaceHeld.Of(_things[id])).OrderBy(place => place.Number),
    ];

    public IReadOnlyList<SnapshotThing> Held(Role kind) =>
        [.. Along(Study, PlatformRoles.Holding).Where(id => _relationships.Contains(new RelationshipEnds(id, Is, Bound(kind)))).Select(id => _things[id])];

    public int CountOf(Role kind) => _relationships.Count(edge => edge.Predicate == Is && edge.Target == Bound(kind));

    public Guid AddHomes(string kind, double? homes, double plots, double plotSquareMetres, double footprintSquareMetresPerHome = 20)
    {
        var element = AddElement(kind, PhyllotaxisRoles.HomeElement);
        Figures[element] = new()
        {
            ["homes"] = homes, ["plots"] = plots, ["plotSquareMetres"] = plotSquareMetres, ["footprintSquareMetresPerHome"] = footprintSquareMetresPerHome,
        };
        return element;
    }

    public Guid AddService(string kind, Role zone, double plots, double landSquareMetres, Role? landBasis = null, Role? alsoOfKind = null)
    {
        var element = AddElement(kind, PhyllotaxisRoles.ServiceElement);
        if (alsoOfKind is not null) MakeItsKindAlso(alsoOfKind, element);
        return GiveLand(element, zone, plots, landSquareMetres, landBasis);
    }

    public Guid AddService(Role service, Role zone, double plots, double landSquareMetres)
    {
        var element = Put(Guid.NewGuid(), $"Willow Bend {service.Word}");
        Relate(element, Is, Bound(service));
        Relate(Study, Bound(PlatformRoles.Holding), element);
        return GiveLand(element, zone, plots, landSquareMetres, null);
    }

    public Guid MarkAnEntrance(long number, double east, double north) => Hold(
        Study, LandIntakeRoles.VillageEntrance,
        Put(Guid.NewGuid(), $"entrance {number}", ("number", number), ("longitude", At(east, north)[0]), ("latitude", At(east, north)[1])));

    public void SwitchOffTheHubAt(Guid entrance) => Write(entrance, _things[entrance].Name!, "mobilityHubs", 0);

    public Guid AddTechnical(string kind, double? landSquareMetres, Role? alsoOfKind = null)
    {
        var element = AddElement(kind, PhyllotaxisRoles.TechnicalElement);
        if (alsoOfKind is not null) MakeItsKindAlso(alsoOfKind, element);
        Figures[element] = new() { ["landHectares"] = landSquareMetres / 10_000 };
        return element;
    }

    private void MakeItsKindAlso(Role kind, Guid element) =>
        Relate(_relationships.Single(edge => edge.Subject == element && edge.Predicate == Is).Target, Is, Bound(kind));

    public Guid AddFoodBuilding(string kind, double landSquareMetres)
    {
        var element = AddElement(kind, PhyllotaxisRoles.FoodBuildingElement);
        Figures[element] = new() { ["landHectares"] = landSquareMetres / 10_000 };
        return element;
    }

    public Guid AddGreenhouses(string kind, double bays)
    {
        var element = AddElement(kind, PhyllotaxisRoles.CooledGreenhouseFarmingType);
        Figures[element] = new() { ["greenhouseBays"] = bays };
        return element;
    }

    public void Choose(Role streetLayout) => Relate(Study, Bound(PhyllotaxisRoles.HasStreetLayout), Bound(streetLayout));

    public void PlaceFirst(Role placingOrder) => ChooseInstead(PhyllotaxisRoles.HasPlacingOrder, placingOrder);

    public void PlaceFirstBesideTheVillage(Role placingOrder) => ChooseInstead(PhyllotaxisRoles.HasPlacingOrderBesideTheVillage, placingOrder);

    private void ChooseInstead(Role predicate, Role choice)
    {
        _relationships.RemoveWhere(edge => edge.Subject == Study && edge.Predicate == Bound(predicate));
        Relate(Study, Bound(predicate), Bound(choice));
    }

    public IReadOnlyList<string> Words(Role predicate) => [.. Along(Study, predicate).Select(id => _things[id].Name!).Order(StringComparer.Ordinal)];

    public void SetGrid(string property, Func<int, int, double> valueAt)
    {
        var values = Enumerable.Range(0, GridPoints * GridPoints).Select(cell => valueAt(cell % GridPoints, cell / GridPoints)).ToList();
        var grid = new StoredGrid(OriginLatitude, OriginLongitude, CellMetres, LatitudeStep, LongitudeStep, GridPoints, GridPoints, values);
        Write(Site, _things[Site].Name!, property, grid.Written());
    }

    public void TakeAway(string gridOfTheSite) => _things[Site].Properties.Remove(gridOfTheSite);

    public void Undeclare(Role role) => _relationships.RemoveWhere(edge => edge.Subject == role.Id);

    public Guid ShareALayer(Guid kind, object geometry)
    {
        var feature = Hold(Site, LandIntakeRoles.SiteLayerFeature, Put(Guid.NewGuid(), "a shared shape", ("geometry", geometry)));
        Relate(feature, Bound(LandIntakeRoles.OfLayerKind), kind);
        return feature;
    }

    public Guid AddAZone(object geometry, params LandUse[] notAllowed)
    {
        var zone = ShareALayer(Bound(LandIntakeRoles.PlanningZone), geometry);
        foreach (var use in PhyllotaxisRoles.UsesOfTheLand.Where(use => notAllowed.Contains(use.Value)))
            Relate(zone, Bound(LandIntakeRoles.DoesNotAllow), Bound(use.Key));
        return zone;
    }

    public void LimitTheZone(Guid zone, Role limit, double figure) => Relate(
        Hold(zone, LandIntakeRoles.ZoneLimit, Put(Guid.NewGuid(), $"zone {limit.Word}", ("limitFigure", figure))),
        Bound(LandIntakeRoles.Limits), Bound(limit));

    public static object Polygon(double west, double south, double east, double north) => new
    {
        type = "Polygon",
        coordinates = new[] { new[] { At(west, south), At(east, south), At(east, north), At(west, north), At(west, south) } },
    };

    public static object Line(double fromEast, double fromNorth, double toEast, double toNorth) =>
        new { type = "LineString", coordinates = new[] { At(fromEast, fromNorth), At(toEast, toNorth) } };

    public static object Collection(params object[] geometries) => new { type = "GeometryCollection", geometries };

    public void GiveEveryPlaceANewIdentifierAsAPromotionDoes()
    {
        foreach (var old in PhyllotaxisRoles.Places.Concat(PhyllotaxisRoles.Drawn).SelectMany(Held).Select(thing => thing.Id).ToList())
        {
            var copy = Guid.NewGuid();
            _things[copy] = _things[old] with { Id = copy };
            _things.Remove(old);
            foreach (var edge in _relationships.Where(edge => edge.Subject == old || edge.Target == old).ToList())
            {
                _relationships.Remove(edge);
                _relationships.Add(new RelationshipEnds(edge.Subject == old ? copy : edge.Subject, edge.Predicate, edge.Target == old ? copy : edge.Target));
            }
        }
    }

    public HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        Asked.Add(path);
        if (path == "/api/time")
            return AnswersTheModelClock ? Json(new { now = ModelTime, rate = 1.0 }) : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        if (path == "/api/snapshots") return Json(new SnapshotReadResult(1, Snapshot()));
        if (path == $"/api/things/{Study}/properties")
            return Json(Inputs.ToDictionary(input => $"SiteStudy.{input.Key}", input => new { Value = input.Value }));
        if (path == "/api/things/properties")
            return Json(Uri.UnescapeDataString(request.RequestUri.Query).Split("ids=")[1].Split('&')[0].Split(',').Select(Guid.Parse).ToDictionary(
                id => id.ToString(), id => Figures[id].ToDictionary(figure => $"Element.{figure.Key}", figure => new { Value = figure.Value })));
        if (path == "/api/model/fragment")
        {
            var fragment = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.Clone();
            Fragments.Add(fragment);
            if (FragmentStatus == HttpStatusCode.OK) Take(fragment);
            return new HttpResponseMessage(FragmentStatus) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }
        throw new InvalidOperationException($"unexpected request to {path}");
    }

    private void Take(JsonElement fragment)
    {
        foreach (var thing in fragment.GetProperty("Things").EnumerateArray())
            foreach (var property in thing.GetProperty("Properties").EnumerateObject())
                Write(thing.GetProperty("Id").GetGuid(), thing.GetProperty("Name").GetString()!, property.Name, property.Value.GetProperty("value"));
        foreach (var edge in fragment.GetProperty("Retractions").EnumerateArray()) _relationships.Remove(EndsOf(edge));
        foreach (var edge in fragment.GetProperty("Relationships").EnumerateArray()) _relationships.Add(EndsOf(edge));
    }

    private static RelationshipEnds EndsOf(JsonElement edge) =>
        new(edge.GetProperty("Subject").GetGuid(), edge.GetProperty("Predicate").GetGuid(), edge.GetProperty("Target").GetGuid());

    public SnapshotDocument Snapshot() => new(
        1, [.. _things.Values],
        [.. _relationships.Select(edge => new SnapshotRelationship(Guid.NewGuid(), null, edge.Subject, edge.Predicate, edge.Target, [], null, []))]);

    private Guid Put(Guid id, string name, params (string Property, object Value)[] properties)
    {
        _things[id] = new SnapshotThing(id, name, false, [], null, [], null);
        foreach (var (property, value) in properties) Write(id, name, property, value);
        return id;
    }

    private void Write(Guid id, string name, string property, object value)
    {
        if (!_things.ContainsKey(id)) Put(id, name);
        _things[id].Properties[property] = new SnapshotProperty(JsonSerializer.SerializeToElement(value), null, null);
    }

    private Guid LayerKindKeptOff(string name, Guid unknownUntilShared)
    {
        var kind = Put(Guid.NewGuid(), name);
        Relate(Bound(LandIntakeRoles.SiteStudy), Bound(PhyllotaxisRoles.KeepsOffGroundOf), kind);
        Relate(kind, Bound(PhyllotaxisRoles.LeavesUnknownUntilShared), unknownUntilShared);
        return kind;
    }

    private Guid AddElement(string kind, Role above)
    {
        var archetype = Put(Guid.NewGuid(), kind);
        Relate(archetype, Is, Bound(above));
        var element = Put(Guid.NewGuid(), $"Willow Bend {kind}");
        Relate(element, Is, archetype);
        Relate(Study, Bound(PlatformRoles.Holding), element);
        return element;
    }

    private Guid GiveLand(Guid element, Role zone, double plots, double landSquareMetres, Role? landBasis)
    {
        var kind = _relationships.Single(edge => edge.Subject == element && edge.Predicate == Is).Target;
        Relate(kind, Bound(PhyllotaxisRoles.BelongsIn), Bound(zone));
        if (landBasis is not null) Relate(kind, Bound(PhyllotaxisRoles.HasLandBasis), Bound(landBasis));
        Figures[element] = new() { ["plots"] = plots, ["landHectares"] = landSquareMetres / 10_000 };
        return element;
    }

    private Guid Hold(Guid holder, Role kind, Guid held)
    {
        Relate(holder, Bound(PlatformRoles.Holding), held);
        Relate(held, Is, Bound(kind));
        return held;
    }

    private void Relate(Guid subject, Guid predicate, Guid target) => _relationships.Add(new RelationshipEnds(subject, predicate, target));

    private static double[] At(double east, double north) =>
        [OriginLongitude + east / CellMetres * LongitudeStep, OriginLatitude + north / CellMetres * LatitudeStep];

    private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"),
    };
}

public sealed record PlaceHeld(Guid Id, long? Number, double EastMetres, double NorthMetres, double HeightMetres, double SlopePercent)
{
    public (double EastMetres, double NorthMetres, double HeightMetres, double SlopePercent) ToTheMillimetre =>
        (Math.Round(EastMetres, 3), Math.Round(NorthMetres, 3), Math.Round(HeightMetres, 3), Math.Round(SlopePercent, 3));

    public static PlaceHeld Of(SnapshotThing thing) => new(
        thing.Id, thing.StatedWholeNumber("number"),
        (thing.StatedNumber("longitude")!.Value - ModelOfAStudy.OriginLongitude) / ModelOfAStudy.LongitudeStep * ModelOfAStudy.CellMetres,
        (thing.StatedNumber("latitude")!.Value - ModelOfAStudy.OriginLatitude) / ModelOfAStudy.LatitudeStep * ModelOfAStudy.CellMetres,
        thing.StatedNumber("heightMetres")!.Value, thing.StatedNumber("slopePercent")!.Value);
}
