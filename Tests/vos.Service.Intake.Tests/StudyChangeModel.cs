using System.Text.Json;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Tests;

// Two submitters' studies, and the marks, bounds and rules that say what a submitter may change.
internal sealed class StudyChangeModel
{
    public static readonly Guid Site = Of("site");
    public static readonly Guid Study = Of("study");
    public static readonly Guid Submission = Of("submission");
    public static readonly Guid UrbanLand = Of("systemLand:urban");
    public static readonly Guid FoodLand = Of("systemLand:food");
    public static readonly Guid Greenhouse = Of("element:greenhouse");
    public static readonly Guid OtherUrbanLand = StableIdentity.Derive(BrokerSnapshot.OtherSubmissionId, "systemLand:urban");

    public static readonly Guid Population = Named("Site population");
    public static readonly Guid HouseholdSize = Named("Site householdSize");
    public static readonly Guid SiteNotes = Named("Site notes");
    public static readonly Guid Share = Named("SystemLand statedSharePercent");
    public static readonly Guid Included = Named("VillageElement includedByPerson");
    public static readonly Guid Levels = Named("SiteStudy townhomeLevels");
    public static readonly Guid Irrigated = Named("SiteStudy foodLandIrrigated");
    public static readonly Guid HasStreetLayout = Named("hasStreetLayout");
    public static readonly Guid Grid = Named("GridLayout");
    public static readonly Guid Radial = Named("RadialLayout");
    public static readonly Guid Promoted = Named("Promoted");
    public static readonly Guid Rejected = Named("Rejected");
    public static readonly Guid ResolvedAs = Named("resolvedAs");
    public static readonly Guid FormerlyResolvedAs = Named("formerlyResolvedAs");
    public static readonly Guid LastChangedBy = Named("lastChangedBy");
    public static readonly Guid ReviewingSide = Named("ReviewingSide");

    private readonly List<SnapshotThing> _things = [];
    private readonly List<SnapshotRelationship> _relationships = [];

    public StudyChangeModel()
    {
        foreach (var predicate in (string[])["is", "has", "binds", "namesPropertyOf", "adjustableBy", "highestHeldBy", "fallsBackTo",
                     "requires", "along", "reaching", "resolvedAs", "formerlyResolvedAs", "lastChangedBy", "hasStreetLayout"])
            Thing(Named(predicate), predicate);

        Bind(LandIntakeRoles.AdjustableBy, "adjustableBy");
        Bind(LandIntakeRoles.HighestHeldBy, "highestHeldBy");
        Bind(LandIntakeRoles.FallsBackTo, "fallsBackTo");
        Bind(LandIntakeRoles.Requires, "requires");
        Bind(LandIntakeRoles.Along, "along");
        Bind(LandIntakeRoles.Reaching, "reaching");
        Bind(LandIntakeRoles.ResolvedAs, "resolvedAs");
        Bind(LandIntakeRoles.FormerlyResolvedAs, "formerlyResolvedAs");
        Thing(Named("Submitter"), "Submitter");
        Bind(LandIntakeRoles.Submitter, "Submitter");
        Bind(LandIntakeRoles.LastChangedBy, "lastChangedBy");
        Thing(ReviewingSide, "ReviewingSide", ("wording", """{"en":"the reviewing side","de":"die prüfende Seite"}"""));
        Bind(LandIntakeRoles.ReviewingSide, "ReviewingSide");
        Thing(Promoted, "Promoted");
        Thing(Rejected, "Rejected");

        Kind("Site", ("population", "vos.LongInteger"), ("householdSize", "vos.Double"), ("notes", "vos.String"));
        Kind("SiteStudy", ("townhomeLevels", "vos.LongInteger"), ("townhomeMostLevels", "vos.LongInteger"), ("foodLandIrrigated", "vos.Boolean"));
        Stating(Named("SiteStudy"), "townhomeLevels", 2);
        Stating(Named("SiteStudy"), "townhomeMostLevels", 3);
        Stating(Named("SiteStudy"), "foodLandIrrigated", true);
        Kind("SystemLand", ("statedSharePercent", "vos.Double"));
        Kind("VillageElement", ("includedByPerson", "vos.Boolean"));
        Kind("Greenhouse");
        Relate(Named("Greenhouse"), "is", Named("VillageElement"));
        Kind("StreetLayout");
        foreach (var layout in (Guid[])[Grid, Radial])
        {
            Thing(layout, layout == Grid ? "GridLayout" : "RadialLayout");
            Relate(layout, "is", Named("StreetLayout"));
        }

        Input(Population, "Site", "population", 1, 100_000, 1);
        Input(HouseholdSize, "Site", "householdSize", 1, 12, 0.1);
        Input(Share, "SystemLand", "statedSharePercent", 0, 100, 1);
        Input(Included, "VillageElement", "includedByPerson");
        Thing(SiteNotes, "Site notes", ("namedProperty", "notes"));
        Relate(SiteNotes, "namesPropertyOf", Named("Site"));
        var mostShare = Named("SystemLand mostSharePercent");
        Thing(mostShare, "SystemLand mostSharePercent", ("namedProperty", "mostSharePercent"));
        Relate(Share, "highestHeldBy", mostShare);
        var shareByDefault = Named("SystemLand shareByDefaultPercent");
        Thing(shareByDefault, "SystemLand shareByDefaultPercent", ("namedProperty", "shareByDefaultPercent"));
        Relate(Share, "fallsBackTo", shareByDefault);
        Input(Levels, "SiteStudy", "townhomeLevels", 1, 30, 1);
        Input(Irrigated, "SiteStudy", "foodLandIrrigated");
        var mostLevels = Named("SiteStudy townhomeMostLevels");
        Thing(mostLevels, "SiteStudy townhomeMostLevels", ("namedProperty", "townhomeMostLevels"));
        Relate(Levels, "highestHeldBy", mostLevels);

        Relate(HasStreetLayout, "adjustableBy", Named("Submitter"));
        var oneLayout = Named("SiteStudyHasOneStreetLayout");
        Thing(oneLayout, "SiteStudyHasOneStreetLayout", ("maximum", 1));
        Relate(Named("SiteStudy"), "requires", oneLayout);
        Relate(oneLayout, "along", HasStreetLayout);
        Relate(oneLayout, "reaching", Named("StreetLayout"));

        Submitted(WillowBend.SubmissionId, "Willow Bend");
        Submitted(BrokerSnapshot.OtherSubmissionId, "Alder Rise");
        Relate(Study, "hasStreetLayout", Grid);
    }

    public static Guid Named(string name) => WillowBend.TermId(name);

    public StudyChangeModel Relate(Guid subject, string predicate, Guid target)
    {
        _relationships.Add(new SnapshotRelationship(Guid.NewGuid(), null, subject, Named(predicate), target, [], null, []));
        return this;
    }

    public StudyChangeModel Unbound(Role role)
    {
        _relationships.RemoveAll(relationship => relationship.SubjectId == role.Id);
        return this;
    }

    public StudyChangeModel Without(Guid thing)
    {
        _things.RemoveAll(held => held.Id == thing);
        _relationships.RemoveAll(relationship => relationship.SubjectId == thing || relationship.TargetId == thing);
        return this;
    }

    public StudyChangeModel Stating(Guid thing, string property, object? value)
    {
        var at = _things.FindIndex(held => held.Id == thing);
        var values = new Dictionary<string, SnapshotProperty>(_things[at].Properties);
        if (value is null) values.Remove(property);
        else values[property] = Value(value) with { TypeInfo = values.GetValueOrDefault(property)?.TypeInfo };
        _things[at] = _things[at] with { Properties = values };
        return this;
    }

    public StudyChangeModel WorkingOut(Guid thing, string kind, string property, object value)
    {
        var at = _things.FindIndex(held => held.Id == thing);
        _things[at] = _things[at] with
        {
            InheritedOverrides = new() { [Named(kind).ToString()] = new InheritedPropertySet(kind, new() { [property] = Value(value) }, null) },
        };
        return this;
    }

    public static Guid Entrance(int number) => Of($"entrance:{number}");

    // A site from 10.00 to 10.01 degrees north and from 20.00 to 20.01 degrees east.
    public StudyChangeModel WithABorder()
    {
        Thing(Of("parcel"), "Willow Bend Parcel-01", ("boundary", new
        {
            type = "Polygon",
            coordinates = new double[][][] { [[20.0, 10.0], [20.01, 10.0], [20.01, 10.01], [20.0, 10.01], [20.0, 10.0]] },
        }));
        Kind("VillageEntrance");
        Stating(Named("VillageEntrance"), "mobilityHubs", 1);
        return Relate(Site, "has", Of("parcel")).Bind(LandIntakeRoles.VillageEntrance, "VillageEntrance");
    }

    public StudyChangeModel WithAnEntrance(int number, double latitude, double longitude) =>
        Thing(Entrance(number), $"Willow Bend Site Study entrance {number}", ("number", number), ("latitude", latitude), ("longitude", longitude))
            .Relate(Entrance(number), "is", Named("VillageEntrance"))
            .Relate(Study, "has", Entrance(number));

    public static Guid Zone(int number) => Of($"zone:{number}");

    public static Guid LimitOfZone(Guid zone, string limited) => Of($"zone:{zone}:limit:{Named(limited)}");

    public StudyChangeModel WithWhatZonesSay()
    {
        foreach (var predicate in (string[])["ofLayerKind", "doesNotAllow", "limits"]) Thing(Named(predicate), predicate);
        foreach (var kind in (string[])["SiteLayerFeature", "LayerKind", "ZoneLimit", "ZoneUse", "CodeLimit"]) Kind(kind);
        void Member(string name, string kind) => Thing(Named(name), name).Relate(Named(name), "is", Named(kind));
        Member("PlanningZone", "LayerKind");
        Member("FloodZone", "LayerKind");
        Member("HomesUse", "ZoneUse");
        Member("ParksUse", "ZoneUse");
        Member("LeastDistanceToTheBorder", "CodeLimit");
        Member("MostHomesPerHectare", "CodeLimit");

        return Bind(PlatformRoles.Holding, "has").Bind(LandIntakeRoles.SiteLayerFeature, "SiteLayerFeature")
            .Bind(LandIntakeRoles.OfLayerKind, "ofLayerKind").Bind(LandIntakeRoles.PlanningZone, "PlanningZone")
            .Bind(LandIntakeRoles.DoesNotAllow, "doesNotAllow").Bind(LandIntakeRoles.ZoneLimit, "ZoneLimit").Bind(LandIntakeRoles.Limits, "limits")
            .Bind(LandIntakeRoles.ZoneUse, "ZoneUse").Bind(LandIntakeRoles.CodeLimit, "CodeLimit");
    }

    public StudyChangeModel WithAZone(
        Guid zone, string layerKind = "PlanningZone", double south = 10.0, Guid? site = null, bool geometryIsHeldAsText = false)
    {
        object geometry = new
        {
            type = "Polygon",
            coordinates = new double[][][] { [[20.0, south], [20.005, south], [20.005, south + 0.005], [20.0, south]] },
        };
        return Thing(zone, "Willow Bend Site zone", ("geometry", geometryIsHeldAsText ? JsonSerializer.Serialize(geometry) : geometry))
            .Relate(zone, "is", Named("SiteLayerFeature"))
            .Relate(zone, "ofLayerKind", Named(layerKind))
            .Relate(site ?? Site, "has", zone);
    }

    public StudyChangeModel LimitingTheZone(Guid zone, string limited, double figure, string source) =>
        Thing(LimitOfZone(zone, limited), $"Willow Bend Site zone {limited}", ("limitFigure", figure), ("statedSource", source))
            .Relate(LimitOfZone(zone, limited), "is", Named("ZoneLimit"))
            .Relate(LimitOfZone(zone, limited), "limits", Named(limited))
            .Relate(zone, "has", LimitOfZone(zone, limited));

    public SnapshotDocument Build() => new(0, _things, _relationships);

    public string Answer() => JsonSerializer.Serialize(
        new SnapshotReadResult(0, Build()), new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private void Submitted(string submissionId, string name)
    {
        Guid Id(string role) => StableIdentity.Derive(submissionId, role);
        void Member(Guid id, string kind, string word, params (string Name, object Value)[] values)
        {
            Thing(id, $"{name} {word}", values);
            Relate(id, "is", Named(kind));
        }

        Member(Id("site"), "Site", "Site", ("population", 500));
        Member(Id("study"), "SiteStudy", "Site Study");
        Thing(Id("submission"), $"{name} Submission", ("submissionId", submissionId));
        Thing(Id("contact"), $"{name} Contact", (FindingsReader.EmailAddressProperty, BrokerSnapshot.AddressOn(name)));
        Member(Id("systemLand:urban"), "SystemLand", "Urban Land", ("shareByDefaultPercent", 30.0), ("mostSharePercent", 40.0));
        Member(Id("systemLand:food"), "SystemLand", "Food Land", ("shareByDefaultPercent", 60.0), ("mostSharePercent", 70.0));
        Member(Id("element:greenhouse"), "Greenhouse", "Greenhouse");
        Relate(Id("study"), "has", Id("systemLand:urban"));
        Relate(Id("study"), "has", Id("systemLand:food"));
        Relate(Id("study"), "has", Id("element:greenhouse"));
    }

    private void Input(Guid id, string kind, string property, double? lowest = null, double? highest = null, double? step = null)
    {
        Thing(id, $"{kind} {property}", ("namedProperty", property));
        if (lowest is { } least) Stating(id, "lowest", least);
        if (highest is { } most) Stating(id, "highest", most);
        if (step is { } size) Stating(id, "stepSize", size);
        Relate(id, "namesPropertyOf", Named(kind));
        Relate(id, "adjustableBy", Named("Submitter"));
    }

    public StudyChangeModel Bind(Role role, string bound) => Thing(role.Id, role.Word).Relate(role.Id, "binds", Named(bound));

    private void Kind(string name, params (string Property, string Type)[] declared) =>
        _things.Add(new SnapshotThing(Named(name), name, true,
            declared.ToDictionary(property => property.Property, property => Value(null) with { TypeInfo = property.Type }),
            null, [], null));

    public StudyChangeModel Thing(Guid id, string name, params (string Name, object Value)[] values)
    {
        _things.Add(new SnapshotThing(id, name, false, values.ToDictionary(value => value.Name, value => Value(value.Value)), null, [], null));
        return this;
    }

    private static SnapshotProperty Value(object? value) => new(JsonSerializer.SerializeToElement(value), null, null);

    private static Guid Of(string role) => StableIdentity.Derive(WillowBend.SubmissionId, role);
}
