using System.Net;
using System.Text;
using System.Text.Json;
using vos.Service.Ecotone.Services;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Ecotone.Tests;

// A model that answers the step's reads and keeps what it writes. The site is 1,000 m wide and rises 0.6 m every 50 m to the east.
// A street of 10 m runs east from the entrance at (100, 500) to (700, 500), and one of 8 m north from (400, 500) to (400, 700).
// The fire and pipe tables are made up and are no code's figures.
public sealed class ModelOfADrawnVillage
{
    private const int GridPoints = 21;
    private const double CellMetres = 50;

    public static readonly DateTimeOffset Now = new(2027, 9, 20, 8, 0, 0, TimeSpan.Zero);

    private static readonly StoredGrid Layout = new(25, 55, CellMetres, 0.00045, 0.0005, GridPoints, GridPoints, []);

    private readonly Guid _binds = Guid.NewGuid();
    private readonly Guid _is = Guid.NewGuid();
    private readonly Dictionary<Guid, SnapshotThing> _things = [];
    private readonly HashSet<RelationshipEnds> _relationships = [];
    private readonly Dictionary<Role, Guid> _bound = [];
    private readonly Dictionary<Guid, Dictionary<string, object?>> _figures = [];

    public ModelOfADrawnVillage()
    {
        Put(_binds, RoleBindings.BindsPredicateName);
        Put(_is, "is");
        foreach (var role in EcotoneRoles.All.Concat([LandIntakeRoles.SiteStudy, LandIntakeRoles.StudiedSite, PlatformRoles.Holding]).Distinct())
        {
            _bound[role] = Put(Guid.NewGuid(), role.Word);
            Put(role.Id, role.Word);
            Relate(role.Id, _binds, _bound[role]);
        }

        Relate(Bound(EcotoneRoles.StormWaterBasinPlot), _is, Bound(EcotoneRoles.TechnicalPlot));
        Relate(Bound(LandIntakeRoles.SiteStudy), Bound(EcotoneRoles.KeepsOffGroundOf), Put(Guid.NewGuid(), "FlowPath", ("gridCode", 2)));

        Study = Put(Guid.NewGuid(), "Willow Bend Site Study", ("layoutWorkedOutAt", Now.AddMinutes(-5)));
        Site = Put(Guid.NewGuid(), "Willow Bend");
        Relate(Study, _is, Bound(LandIntakeRoles.SiteStudy));
        Relate(Study, Bound(LandIntakeRoles.StudiedSite), Site);
        Hold(Site, LandIntakeRoles.Parcel, Put(Guid.NewGuid(), "parcel", ("boundary", new
        {
            type = "Polygon", coordinates = new[] { new[] { Place(-25, -25), Place(1025, -25), Place(1025, 1025), Place(-25, 1025), Place(-25, -25) } },
        })));
        SetGrid("terrainHeightGrid", (column, _) => 0.6 * column);
        SetGrid("runoffClassOneInHundredBuiltOverGrid", (_, _) => 0);
        SetGrid("standingWaterOneInHundredBuiltOverGrid", (_, _) => 0);

        var valley = Put(Guid.NewGuid(), "Valley");
        var country = Put(Guid.NewGuid(), "Country");
        Relate(Site, Bound(LandIntakeRoles.PlaceNesting), valley);
        Relate(valley, Bound(LandIntakeRoles.PlaceNesting), country);

        AddStreet(1, 10, (100, 500), (700, 500));
        AddStreet(2, 8, (400, 500), (400, 700));
        Entrance = Hold(Study, LandIntakeRoles.VillageEntrance, Put(Guid.NewGuid(), "entrance 1", [("number", 1), .. At(100, 500)]));
        Hold(Study, EcotoneRoles.VillageCore, Put(Guid.NewGuid(), "core", At(400, 500)));

        var townhomes = Hold(Study, Put(Guid.NewGuid(), "Townhome"), Put(Guid.NewGuid(), "Willow Bend Townhome"));
        ElementOfTheHomes = townhomes;
        _figures[townhomes] = new() { ["grossFloorAreaSquareMetresPerHome"] = 150, ["footprintSquareMetresPerHome"] = 75, ["fullLevels"] = 2 };
        TwoHomes = AddPlot(EcotoneRoles.HomePlot, townhomes, 1, 200, 520, homes: 2);
        OneHome = AddPlot(EcotoneRoles.HomePlot, townhomes, 2, 420, 650, homes: 1);
        AddPlot(EcotoneRoles.ServicePlot, AddElement(EcotoneRoles.EmergencyResponder), 1, 600, 480);
        AddPlot(EcotoneRoles.ServicePlot, AddElement(EcotoneRoles.Park), 1, 300, 460);
        foreach (var element in EcotoneRoles.Elements.Except([EcotoneRoles.SewerGridConnection, EcotoneRoles.ClimateSensors])) Include(AddElement(element), false);
        Sewer = Include(AddElement(EcotoneRoles.SewerGridConnection), true);
        Include(AddElement(EcotoneRoles.ClimateSensors), true);

        SewerPipeSizeTable = AddTable(EcotoneRoles.SewerPipeSizeTable, country);
        Hold(SewerPipeSizeTable, EcotoneRoles.SewerPipeSize, Put(Guid.NewGuid(), "200", ("diameterMillimetres", 200), ("leastGradientPercent", 0.5)));
        FireFlowTable = AddTable(EcotoneRoles.FireFlowTable, country, ("shareOfTheFlowWithSprinklers", 0.2), ("leastFlowWithSprinklersLitresPerSecond", 40));
        Hold(FireFlowTable, EcotoneRoles.FireFlowStep, Put(
            Guid.NewGuid(), "homes", ("homesUpTo", 2), ("floorAreaUpToSquareMetres", 300), ("litresPerSecond", 50), ("hours", 1)));
        Hold(FireFlowTable, EcotoneRoles.FireFlowStep, Put(Guid.NewGuid(), "others", ("floorAreaUpToSquareMetres", 5000), ("litresPerSecond", 90), ("hours", 3)));
        HydrantSpacingTable = AddTable(EcotoneRoles.HydrantSpacingTable, country);
        Hold(HydrantSpacingTable, EcotoneRoles.HydrantSpacingStep, Put(
            Guid.NewGuid(), "spacing", ("flowUpToLitresPerSecond", 100), ("leastHydrants", 1), ("spacingMetres", 500), ("longestDistanceMetres", 1000)));
    }

    public Guid Study { get; }
    public Guid Site { get; }
    public Guid Entrance { get; }
    public Guid TwoHomes { get; }
    public Guid OneHome { get; }
    public Guid Sewer { get; }
    public Guid FireFlowTable { get; }
    public Guid HydrantSpacingTable { get; }
    public Guid SewerPipeSizeTable { get; }
    private Guid ElementOfTheHomes { get; }

    public bool AnswersTheModelClock { get; set; } = true;
    public List<JsonElement> Fragments { get; } = [];

    public Dictionary<string, object?> Inputs { get; } = new()
    {
        ["floodHazardDepthMetres"] = 0.3,
        ["farthestHomeFromAStreetMetres"] = 60,
        ["farthestEntranceFromAStreetMetres"] = 60,
        ["narrowestFireLaneMetres"] = 5,
        ["narrowestFireLaneAtHydrantsMetres"] = 7,
        ["longestDeadEndWithoutTurnaroundMetres"] = 30,
        ["statedEmergencyClearLaneWidthMetres"] = null,
        ["streetInsideBlocksWidthMetres"] = 10,
        ["buildingsOtherThanHomesHaveSprinklers"] = true,
        ["fireFlowLevelHeightMetres"] = 3,
        ["householdSize"] = 5,
        ["domesticWaterLitresPerResidentPerDay"] = 200,
        ["sewageShareOfDomesticWater"] = 0.8,
        ["sewerPipeManningRoughness"] = 0.013,
        ["leastSewerCoverMetres"] = 1,
        ["deepestSewerInvertMetres"] = 6,
        ["greatestSewerVelocityMetresPerSecond"] = 3,
        ["greatestSewerFillingPercent"] = 75,
        ["sewerManholeSpacingMetres"] = 100,
        ["sewerPeakFactorOfASmallVillage"] = 5,
        ["mostPeopleOfASmallVillageForTheSewerPeak"] = 500,
        ["sewerPeakFactorForOneThousandPeople"] = 4,
        ["sewerPeakFactorExponent"] = 0.15,
        ["productiveFootprintHectares"] = 20,
        ["builtLandWithGreenhousesRadiusMetres"] = 200,
        ["soilMoistureSensorsNeeded"] = 0,
        ["irrigationValveControllersNeeded"] = 0,
        ["wellPumpControllersNeeded"] = 0,
        ["turbineMonitorsNeeded"] = 0,
        ["streetWeatherStationSpacingMetres"] = 250,
        ["gatewayRadioRangeMetres"] = 600,
        ["wildfireRingMetres"] = 10,
    };

    public Guid Bound(Role role) => _bound[role];

    public double? Figure(string property) => _things[Study].StatedNumber(property);

    public DateTime? Instant(string property) => _things[Study].StatedInstant(property);

    public bool States(string property) => _things[Study].StatedValue(property) is { Value.ValueKind: not JsonValueKind.Null };

    public IReadOnlyList<Guid> Along(Guid subject, Role predicate) =>
        [.. _relationships.Where(edge => edge.Subject == subject && edge.Predicate == Bound(predicate)).Select(edge => edge.Target)];

    public IReadOnlyList<SnapshotThing> Held(Role kind) =>
        [.. Along(Study, PlatformRoles.Holding).Where(id => _relationships.Contains(new(id, _is, Bound(kind)))).Select(id => _things[id])];

    public void SetGrid(string property, Func<int, int, double> valueAt) => Write(Site, property, (Layout with
    {
        Values = [.. Enumerable.Range(0, GridPoints * GridPoints).Select(cell => valueAt(cell % GridPoints, cell / GridPoints))],
    }).Written());

    public Guid Include(Guid element, bool included)
    {
        _figures[element] = new() { ["included"] = included ? 1 : 0 };
        return element;
    }

    public Guid ElementOf(Role kind) => Held(kind).Single().Id;

    public void AddEntrance(long number, double east, double north) =>
        Hold(Study, LandIntakeRoles.VillageEntrance, Put(Guid.NewGuid(), $"entrance {number}", [("number", number), .. At(east, north)]));

    public void AddReservoir(double east, double north)
    {
        var reservoir = Hold(Study, LandIntakeRoles.Reservoir, Put(Guid.NewGuid(), "reservoir"));
        Relate(reservoir, Bound(EcotoneRoles.StandsOn), Hold(Study, EcotoneRoles.ReservoirPlace, Put(Guid.NewGuid(), "reservoir place", At(east, north))));
    }

    public void AddWindTurbine(double east, double north) =>
        Hold(Study, EcotoneRoles.WindTurbinePlace, Put(Guid.NewGuid(), "wind turbine place", At(east, north)));

    public void AddAFireFlowRowWithoutAFlow() =>
        Hold(FireFlowTable, EcotoneRoles.FireFlowStep, Put(Guid.NewGuid(), "larger buildings", ("floorAreaUpToSquareMetres", 9000), ("hours", 4)));

    public Guid AddAFireFlowTable(string place, double litresPerSecond)
    {
        var table = AddTable(
            EcotoneRoles.FireFlowTable, _things.Values.Single(thing => thing.Name == place).Id, ("shareOfTheFlowWithSprinklers", 0.2),
            ("leastFlowWithSprinklersLitresPerSecond", 40));
        Hold(table, EcotoneRoles.FireFlowStep, Put(
            Guid.NewGuid(), "homes", ("homesUpTo", 2), ("floorAreaUpToSquareMetres", 300), ("litresPerSecond", litresPerSecond), ("hours", 1)));
        Hold(table, EcotoneRoles.FireFlowStep, Put(
            Guid.NewGuid(), "others", ("floorAreaUpToSquareMetres", 5000), ("litresPerSecond", 90), ("hours", 3)));
        return table;
    }

    public void ForgetOfTheHomes(string figure) => _figures[ElementOfTheHomes].Remove(figure);

    public void Undeclare(Role role) => _relationships.RemoveWhere(edge => edge.Subject == role.Id);

    public void TakeTheFireFlowTableAway() => _relationships.RemoveWhere(edge => edge.Subject == FireFlowTable);

    public void LetGo(Guid held) => _relationships.RemoveWhere(edge => edge.Predicate == Bound(PlatformRoles.Holding) && edge.Target == held);

    public void TakeTheVillageAway()
    {
        Write(Study, "layoutWorkedOutAt", null);
        foreach (var thing in new[] { EcotoneRoles.VillageStreet, EcotoneRoles.HomePlot, EcotoneRoles.ServicePlot }.SelectMany(Held)) LetGo(thing.Id);
    }

    public void GiveEveryDrawnThingANewIdentifierAsAPromotionDoes()
    {
        foreach (var old in EcotoneRoles.Drawn.SelectMany(Held).Select(thing => thing.Id).ToList())
        {
            var copy = Guid.NewGuid();
            _things[copy] = _things[old] with { Id = copy };
            _things.Remove(old);
            foreach (var edge in _relationships.Where(edge => edge.Subject == old || edge.Target == old).ToList())
            {
                _relationships.Remove(edge);
                _relationships.Add(new(edge.Subject == old ? copy : edge.Subject, edge.Predicate, edge.Target == old ? copy : edge.Target));
            }
        }
    }

    public HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path == "/api/time") return AnswersTheModelClock ? Json(new { now = Now, rate = 1.0 }) : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        if (path == "/api/snapshots") return Json(new SnapshotReadResult(1, Snapshot()));
        if (path == $"/api/things/{Study}/properties") return Json(Inputs.ToDictionary(input => $"SiteStudy.{input.Key}", input => new { input.Value }));
        if (path == "/api/things/properties")
            return Json(Uri.UnescapeDataString(request.RequestUri.Query).Split("ids=")[1].Split('&')[0].Split(',').Select(Guid.Parse).ToDictionary(
                id => id.ToString(), id => _figures.GetValueOrDefault(id, []).ToDictionary(figure => $"Element.{figure.Key}", figure => new { figure.Value })));
        if (path != "/api/model/fragment") throw new InvalidOperationException($"unexpected request to {path}");

        var fragment = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.Clone();
        Fragments.Add(fragment);
        Take(fragment);
        return Json(new { });
    }

    private void Take(JsonElement fragment)
    {
        foreach (var thing in fragment.GetProperty("Things").EnumerateArray())
        {
            var id = thing.GetProperty("Id").GetGuid();
            if (!_things.ContainsKey(id)) Put(id, thing.GetProperty("Name").GetString()!);
            foreach (var property in thing.GetProperty("Properties").EnumerateObject()) Write(id, property.Name, property.Value.GetProperty("value"));
        }

        foreach (var edge in fragment.GetProperty("Retractions").Deserialize<List<RelationshipEnds>>()!) _relationships.Remove(edge);
        foreach (var edge in fragment.GetProperty("Relationships").Deserialize<List<RelationshipEnds>>()!) _relationships.Add(edge);
    }

    private SnapshotDocument Snapshot() => new(
        1, [.. _things.Values],
        [.. _relationships.Select(edge => new SnapshotRelationship(Guid.NewGuid(), null, edge.Subject, edge.Predicate, edge.Target, [], null, []))]);

    private void AddStreet(long number, double widthMetres, (double East, double North) from, (double East, double North) to) =>
        Hold(Study, EcotoneRoles.VillageStreet, Put(
            Guid.NewGuid(), $"street {number}", ("number", number), ("widthMetres", widthMetres),
            ("line", new { type = "LineString", coordinates = new[] { Place(from.East, from.North), Place(to.East, to.North) } })));

    public Guid AddPlot(Role kind, Guid element, long number, double east, double north, long? homes = null)
    {
        var plot = Hold(Study, kind, Put(
            Guid.NewGuid(), $"{kind.Word} {number}",
            [("number", number), ("widthMetres", 20), ("depthMetres", 20), ("bearingDegrees", 90), ("homes", homes), .. At(east, north)]));
        Relate(plot, Bound(EcotoneRoles.PlotFor), element);
        return plot;
    }

    private Guid AddElement(Role kind) => Hold(Study, kind, Put(Guid.NewGuid(), $"Willow Bend {kind.Word}"));

    private Guid AddTable(Role kind, Guid place, params (string Property, object? Value)[] properties)
    {
        var table = Put(Guid.NewGuid(), kind.Word, properties);
        Relate(table, _is, Bound(kind));
        Relate(table, Bound(LandIntakeRoles.AppliesIn), place);
        return table;
    }

    private Guid Put(Guid id, string name, params (string Property, object? Value)[] properties)
    {
        _things[id] = new(id, name, false, [], null, [], null);
        foreach (var (property, value) in properties) Write(id, property, value);
        return id;
    }

    private void Write(Guid id, string property, object? value) => _things[id].Properties[property] = new(JsonSerializer.SerializeToElement(value), null, null);

    private Guid Hold(Guid holder, Role kind, Guid held) => Hold(holder, Bound(kind), held);

    private Guid Hold(Guid holder, Guid kind, Guid held)
    {
        Relate(holder, Bound(PlatformRoles.Holding), held);
        Relate(held, _is, kind);
        return held;
    }

    private void Relate(Guid subject, Guid predicate, Guid target) => _relationships.Add(new(subject, predicate, target));

    private static (string Property, object? Value)[] At(double east, double north) =>
        [("latitude", Place(east, north)[1]), ("longitude", Place(east, north)[0])];

    private static double[] Place(double east, double north)
    {
        var position = LocalFrame.Of(Layout).PositionOf(new(east, north));
        return [position.Longitude, position.Latitude];
    }

    private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"),
    };
}
