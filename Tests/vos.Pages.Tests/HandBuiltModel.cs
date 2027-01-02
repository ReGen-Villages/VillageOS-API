using System.Text.Json;
using System.Text.Json.Nodes;

namespace vos.Pages.Tests;

// A small model in the shape a selection of Mycelium's answers with: a few reservoirs, the page that
// compares them, and a second page whose description cannot be read.
internal static class HandBuiltModel
{
    public const string PageRoleId = "a18768bc-b4e7-513c-864f-842d674c1858";
    public const string DisplaySettingsRoleId = "1cb6206a-2726-5008-8188-698b299f5665";
    public const string PredicateRoleId = "86743302-6588-5a93-b6a5-0dde78b092c1";

    public const string ReservoirLevelsPageId = "00000000-0000-4000-8000-000000000101";
    public const string UnreadablePageId = "00000000-0000-4000-8000-000000000102";
    public const string AsenReservoirId = "00000000-0000-4000-8000-000000000201";
    public const string OstraReservoirId = "00000000-0000-4000-8000-000000000202";
    public const string SpringReservoirId = "00000000-0000-4000-8000-000000000203";

    public const string GateWidget = "Gates to the reservoirs";

    public const string ReservoirsToDrainPageId = "00000000-0000-4000-8000-000000000103";
    public const string DrainWidget = "Reservoirs to drain";
    public const string GateCodeForm = "Change a gate code";

    public const string ReservoirCapacitiesPageId = "00000000-0000-4000-8000-000000000104";

    public const string RunningLow = "RunningLow";
    public const string Capacity = "capacityCubicMetres";

    private const string IsId = "00000000-0000-4000-8000-000000000001";
    private const string BindsId = "00000000-0000-4000-8000-000000000002";
    public const string RoleKindId = "00000000-0000-4000-8000-000000000011";
    private const string PredicateKindId = "00000000-0000-4000-8000-000000000012";
    private const string PageKindId = "00000000-0000-4000-8000-000000000013";
    public const string ReservoirKindId = "00000000-0000-4000-8000-000000000014";
    private const string SettingsId = "00000000-0000-4000-8000-000000000021";

    private static readonly object s_reservoirLevels = new
    {
        title = "Reservoir levels",
        compare = new { label = "Reservoir", archetype = ReservoirKindId },
        sections = new object[]
        {
            new
            {
                title = "Levels",
                widgets = new object[]
                {
                    new { type = "kpi", title = "Capacity", value = new { kind = "property", thing = "$scope", property = Capacity } },
                    new { type = "kpi", title = "Reservoirs running low", value = new { kind = "stateCount", state = RunningLow } },
                    new { type = "table", title = "Reservoirs", rows = new { kind = "thingList", archetype = ReservoirKindId } },
                    new
                    {
                        type = "action",
                        title = "Reservoirs to inspect",
                        rows = new { kind = "thingList", archetype = ReservoirKindId },
                        asks = new object[] { new { key = "depthMetres", label = "Depth", kind = "number" } },
                        writes = new { via = "inspections", archetype = "Inspection", predicate = "about", choices = new object[] { new { label = "Cleared" } } },
                    },
                    new
                    {
                        type = "action",
                        title = GateWidget,
                        rows = new { kind = "thingList", archetype = ReservoirKindId },
                        writes = new
                        {
                            via = "gates",
                            choices = new object[] { new { label = "Set the code", act = "setCode", asks = new object[] { new { key = "gateCode", label = "Code", kind = "secret" } } } },
                        },
                    },
                    new
                    {
                        type = "lineSeries",
                        title = "Inflow asked the wrong way round",
                        series = new object[]
                        {
                            new
                            {
                                label = "Inflow",
                                value = new
                                {
                                    kind = "timeseries",
                                    archetype = ReservoirKindId,
                                    happenedAt = "measuredAt",
                                    reduction = "count",
                                    bucketSeconds = 3600,
                                    buckets = 24,
                                    scope = new { viaPredicate = "feeds", direction = "in" },
                                },
                            },
                        },
                    },
                },
            },
        },
    };

    private static readonly object s_reservoirsToDrain = new
    {
        title = DrainWidget,
        sections = new object[]
        {
            new
            {
                title = "Draining",
                widgets = new object[]
                {
                    new
                    {
                        type = "action",
                        title = DrainWidget,
                        rows = new { kind = "thingList", archetype = ReservoirKindId },
                        asks = new object[]
                        {
                            new { key = "into", label = "Into", kind = "choice", options = new { kind = "stateList", state = RunningLow, archetype = ReservoirKindId } },
                        },
                        writes = new
                        {
                            via = "draining",
                            choices = new object[] { new { label = "Drain now" }, new { label = "Drain tomorrow" }, new { label = "Leave full" } },
                        },
                    },
                    new
                    {
                        type = "form",
                        title = GateCodeForm,
                        submit = "Change the code",
                        fields = new object[] { new { key = "gateCode", label = "Code", kind = "secret" } },
                        writes = new { via = "gates", act = "changeCode", archetype = ReservoirKindId },
                    },
                },
            },
        },
    };

    private static readonly object s_reservoirCapacities = new
    {
        title = "Reservoir capacities",
        sections = new object[]
        {
            new
            {
                title = "Capacities",
                widgets = new object[] { new { type = "table", title = "Reservoirs", rows = new { kind = "thingList", archetype = ReservoirKindId } } },
            },
        },
    };

    public static SelectedThings Selected()
    {
        var things = new JsonArray
        {
            Thing(PageRoleId, "Page"),
            Thing(DisplaySettingsRoleId, "DisplaySettings"),
            Thing(PredicateRoleId, "Predicate"),
            Thing(IsId, "is"),
            Thing(BindsId, "binds"),
            Thing(RoleKindId, "Role", isKind: true),
            Thing(PredicateKindId, "Predicate", isKind: true),
            Thing(PageKindId, "Page", isKind: true),
            WithFigures(Thing(ReservoirKindId, "Reservoir", isKind: true, ("lossFraction", "vos.Double", 0.1))),
            Thing(SettingsId, "Display settings"),
            Thing(ReservoirLevelsPageId, "Reservoir levels", ("specification", "vos.String", JsonSerializer.Serialize(s_reservoirLevels))),
            Thing(UnreadablePageId, "Catchment inflow", ("specification", "vos.String", "{ this is not a page description")),
            Thing(ReservoirsToDrainPageId, DrainWidget, ("specification", "vos.String", JsonSerializer.Serialize(s_reservoirsToDrain))),
            Thing(ReservoirCapacitiesPageId, "Reservoir capacities", ("specification", "vos.String", JsonSerializer.Serialize(s_reservoirCapacities))),
            Thing(AsenReservoirId, "Åsen reservoir", (Capacity, "vos.Double", 100.0)),
            Thing(OstraReservoirId, "Östra reservoir", (Capacity, "vos.Double", 300.0)),
            Thing(SpringReservoirId, "Spring reservoir", (Capacity, "vos.Double", 200.0)),
        };
        var relationships = new JsonArray();
        void Relate(string subject, string predicate, string target) => relationships.Add(Relationship(relationships.Count, subject, predicate, target));

        foreach (var role in new[] { PageRoleId, DisplaySettingsRoleId, PredicateRoleId }) Relate(role, IsId, RoleKindId);
        Relate(PageRoleId, BindsId, PageKindId);
        Relate(DisplaySettingsRoleId, BindsId, SettingsId);
        Relate(PredicateRoleId, BindsId, PredicateKindId);
        Relate(IsId, IsId, PredicateKindId);
        Relate(BindsId, IsId, PredicateKindId);
        Relate(ReservoirLevelsPageId, IsId, PageKindId);
        Relate(UnreadablePageId, IsId, PageKindId);
        Relate(ReservoirsToDrainPageId, IsId, PageKindId);
        Relate(ReservoirCapacitiesPageId, IsId, PageKindId);
        foreach (var reservoir in new[] { AsenReservoirId, OstraReservoirId, SpringReservoirId }) Relate(reservoir, IsId, ReservoirKindId);

        return new SelectedThings(things.ToJsonString(), relationships.ToJsonString());
    }

    public const string PropertyNameRoleId = "a44ad23e-44ed-5992-8360-1fdabc1a6240";
    public const string Headroom = "headroomMetres";
    public const string Level = "levelMetres";
    public const string Depth = "depthMetres";

    private const string NamesPropertyOfId = "00000000-0000-4000-8000-000000000003";
    private const string PropertyNameKindId = "00000000-0000-4000-8000-000000000015";
    public const string LossFractionNameId = "00000000-0000-4000-8000-000000000301";

    public static SelectedThings SelectedWithDeclaredInputs()
    {
        var selected = Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        var relationships = JsonNode.Parse(selected.RelationshipsJson)!.AsArray();

        var reservoirKind = things.Single(thing => (string?)thing!["Id"] == ReservoirKindId)!;
        reservoirKind["Properties"]![Level] = new JsonObject { ["typeInfo"] = "vos.Double", ["value"] = null, ["writeKind"] = "ObservationOnly" };
        reservoirKind["DerivedProperties"]![Headroom] = new JsonObject
        {
            ["Expression"] = $"{Depth} - {Level}",
            ["Reads"] = new JsonArray(Depth, Level),
            ["RisesWith"] = new JsonArray(Depth),
            ["FallsWith"] = new JsonArray(Level),
        };
        things.Single(thing => (string?)thing!["Id"] == AsenReservoirId)!["States"] = new JsonArray(RunningLow);

        things.Add(Thing(PropertyNameRoleId, "PropertyName"));
        things.Add(Thing(NamesPropertyOfId, "namesPropertyOf"));
        things.Add(Thing(PropertyNameKindId, "PropertyName", isKind: true));
        things.Add(Thing(
            LossFractionNameId, "Reservoir lossFraction",
            ("namedProperty", "vos.String", "lossFraction"), ("lowest", "vos.Double", 0.0), ("highest", "vos.Double", 0.5), ("stepSize", "vos.Double", 0.01)));

        foreach (var (subject, predicate, target) in new[]
                 {
                     (PropertyNameRoleId, IsId, RoleKindId), (PropertyNameRoleId, BindsId, PropertyNameKindId),
                     (NamesPropertyOfId, IsId, PredicateKindId), (LossFractionNameId, IsId, PropertyNameKindId),
                     (LossFractionNameId, NamesPropertyOfId, ReservoirKindId),
                 })
            relationships.Add(Relationship(relationships.Count, subject, predicate, target));

        return new SelectedThings(things.ToJsonString(), relationships.ToJsonString());
    }

    public const string Drained = "00000000-0000-4000-8000-000000000401";
    public const string LeftFull = "00000000-0000-4000-8000-000000000402";

    // The page's reservoirs are offered both decisions, and leaving one full reaches the state RunningLow along offeredIn.
    public static SelectedThings SelectedWithADecisionOfferedInOneState()
    {
        const string decisionKind = "00000000-0000-4000-8000-000000000017";
        const string decidedAs = "00000000-0000-4000-8000-000000000004";
        const string offeredIn = "00000000-0000-4000-8000-000000000005";
        const string runningLow = "00000000-0000-4000-8000-000000000403";
        var selected = Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        var relationships = JsonNode.Parse(selected.RelationshipsJson)!.AsArray();

        things.Single(thing => (string?)thing!["Id"] == ReservoirsToDrainPageId)!["Properties"]!["specification"]!["value"] = JsonSerializer.Serialize(new
        {
            title = DrainWidget,
            sections = new[]
            {
                new
                {
                    title = "Draining",
                    widgets = new[]
                    {
                        new
                        {
                            type = "action",
                            title = DrainWidget,
                            rows = new { kind = "thingList", archetype = ReservoirKindId },
                            writes = new
                            {
                                choicesFrom = new { from = new { kind = "thingList", archetype = decisionKind }, predicate = decidedAs, offeredIn },
                                choices = Array.Empty<object>(),
                            },
                        },
                    },
                },
            },
        });
        things.Add(Thing(decisionKind, "Decision", isKind: true));
        things.Add(Thing(decidedAs, "decidedAs"));
        things.Add(Thing(offeredIn, "offeredIn"));
        things.Add(Thing(runningLow, RunningLow));
        things.Add(Thing(Drained, "drained"));
        things.Add(Thing(LeftFull, "leftFull"));

        foreach (var (subject, predicate, target) in new[]
                 {
                     (decidedAs, IsId, PredicateKindId), (offeredIn, IsId, PredicateKindId),
                     (Drained, IsId, decisionKind), (LeftFull, IsId, decisionKind), (LeftFull, offeredIn, runningLow),
                 })
            relationships.Add(Relationship(relationships.Count, subject, predicate, target));

        return new SelectedThings(things.ToJsonString(), relationships.ToJsonString());
    }

    public static SelectedThings SelectedWhoseReservoirsAreListedByTheirWords(params (string Reservoir, string English, string German)[] worded)
    {
        var selected = SelectedWithADecisionOfferedInOneState();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        JsonNode PropertiesOf(string thingId) => things.Single(thing => (string?)thing!["Id"] == thingId)!["Properties"]!;

        foreach (var (reservoir, english, german) in worded)
            PropertiesOf(reservoir)["wording"] = new JsonObject
            {
                ["typeInfo"] = "vos.String",
                ["value"] = JsonSerializer.Serialize(new { en = english, de = german }),
            };
        var specification = JsonNode.Parse((string)PropertiesOf(ReservoirsToDrainPageId)["specification"]!["value"]!)!;
        specification["sections"]![0]!["widgets"]![0]!["label"] = "wording";
        PropertiesOf(ReservoirsToDrainPageId)["specification"]!["value"] = specification.ToJsonString();

        return new SelectedThings(things.ToJsonString(), selected.RelationshipsJson);
    }

    public const string AddAReservoirForm = "Add a reservoir";
    public const string CorrectWidget = "Correct a reservoir";

    public static SelectedThings SelectedWhoseWidgetsChangeTheModel()
    {
        var selected = Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        var fields = new { capacity = new { property = $"{{{ReservoirKindId}}}.capacity", type = "vos.Double" } };
        var asksTheCapacity = new { key = "capacity", label = "Capacity", kind = "number" };

        things.Single(thing => (string?)thing!["Id"] == ReservoirsToDrainPageId)!["Properties"]!["specification"]!["value"] = JsonSerializer.Serialize(new
        {
            title = DrainWidget,
            sections = new[]
            {
                new
                {
                    title = "Reservoirs",
                    widgets = new object[]
                    {
                        new
                        {
                            type = "action",
                            title = CorrectWidget,
                            rows = new { kind = "thingList", archetype = ReservoirKindId },
                            writes = new { repeatable = true, choices = new[] { new { label = "Correct", asks = new[] { asksTheCapacity }, changes = new { fields } } } },
                        },
                        new
                        {
                            type = "form",
                            title = AddAReservoirForm,
                            submit = "Add",
                            fields = new object[] { new { key = "name", label = "Name" }, asksTheCapacity },
                            writes = new { adds = new { archetype = ReservoirKindId, nameFrom = "name", fields } },
                        },
                    },
                },
            },
        });

        return new SelectedThings(things.ToJsonString(), selected.RelationshipsJson);
    }

    public const string Feeds = "00000000-0000-4000-8000-000000000006";

    public static SelectedThings SelectedShowingChangesSincePromotion()
    {
        const string followedKind = "00000000-0000-4000-8000-000000000018";
        var selected = Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        var relationships = JsonNode.Parse(selected.RelationshipsJson)!.AsArray();

        var specification = JsonSerializer.SerializeToNode(s_reservoirsToDrain)!;
        specification["sections"]![0]!["widgets"]![0]!["changesSincePromotion"] =
            JsonSerializer.SerializeToNode(new { follows = new { kind = "thingList", archetype = followedKind } });
        things.Single(thing => (string?)thing!["Id"] == ReservoirsToDrainPageId)!["Properties"]!["specification"]!["value"] = specification.ToJsonString();
        things.Add(Thing(followedKind, "FollowedPredicate", isKind: true));
        things.Add(Thing(Feeds, "feeds"));
        relationships.Add(Relationship(relationships.Count, Feeds, IsId, followedKind));
        relationships.Add(Relationship(relationships.Count, Feeds, IsId, PredicateKindId));

        return new SelectedThings(things.ToJsonString(), relationships.ToJsonString());
    }

    public const string LossesPageId = "00000000-0000-4000-8000-000000000107";
    public const string TankKindId = "00000000-0000-4000-8000-000000000016";
    public const string LossFraction = "lossFraction";
    public const string LossWidget = "Loss";
    public const string LossesTable = "Losses";

    private static readonly object s_losses = new
    {
        title = "Losses",
        compare = new { label = "Reservoir", archetype = ReservoirKindId },
        sections = new object[]
        {
            new
            {
                title = "Losses",
                widgets = new object[]
                {
                    new { type = "kpi", title = LossWidget, value = new { kind = "property", thing = "$scope", property = LossFraction } },
                    new
                    {
                        type = "table",
                        title = LossesTable,
                        columns = new object[] { new { key = "name", label = "Reservoir" }, new { key = LossFraction, label = "Loss" } },
                        rows = new { kind = "thingList", archetype = ReservoirKindId },
                    },
                },
            },
        },
    };

    /// <summary>Åsen is a Reservoir and a Tank, and both kinds declare <see cref="LossFraction"/>.</summary>
    public static SelectedThings SelectedWithAPropertyTwoKindsDeclare()
    {
        var selected = Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        var relationships = JsonNode.Parse(selected.RelationshipsJson)!.AsArray();

        things.Add(Thing(TankKindId, "Tank", isKind: true, (LossFraction, "vos.Double", 0.3)));
        things.Add(Thing(LossesPageId, "Losses", ("specification", "vos.String", JsonSerializer.Serialize(s_losses))));
        relationships.Add(Relationship(relationships.Count, AsenReservoirId, IsId, TankKindId));
        relationships.Add(Relationship(relationships.Count, LossesPageId, IsId, PageKindId));

        return new SelectedThings(things.ToJsonString(), relationships.ToJsonString());
    }

    private static JsonObject Relationship(int at, string subject, string predicate, string target) => new()
    {
        ["Id"] = $"00000000-0000-4000-9000-{at:D12}",
        ["Name"] = null,
        ["SubjectId"] = subject,
        ["PredicateId"] = predicate,
        ["TargetId"] = target,
        ["Properties"] = new JsonObject(),
        ["InheritedOverrides"] = null,
        ["States"] = new JsonArray(),
    };

    public const string SpareDepth = "spareDepthMetres";

    public static SelectedThings SelectedWithAnInputOfNoDeclaredDirection()
    {
        var selected = SelectedWithDeclaredInputs();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        things.Single(thing => (string?)thing!["Id"] == ReservoirKindId)!["DerivedProperties"]![SpareDepth] = new JsonObject
        {
            ["Expression"] = $"{Depth} - {Level}",
            ["Reads"] = new JsonArray(Depth, Level),
            ["RisesWith"] = new JsonArray(Depth),
        };
        return new SelectedThings(things.ToJsonString(), selected.RelationshipsJson);
    }

    public const string UsableCapacity = "usableCubicMetres";
    public const string Inflow = "inflowLitresPerDay";

    private static JsonObject WithFigures(JsonObject kind)
    {
        kind["DerivedProperties"] = new JsonObject
        {
            [UsableCapacity] = new JsonObject
            {
                ["Expression"] = $"{Capacity} * (1 - lossFraction)",
                ["Reads"] = new JsonArray(Capacity, "lossFraction"),
                ["RisesWith"] = new JsonArray(Capacity),
                ["FallsWith"] = new JsonArray("lossFraction"),
            },
            [Inflow] = new JsonObject
            {
                ["Function"] = "Sum",
                ["RelatedType"] = "Spring",
                ["Reads"] = new JsonArray("flowLitresPerDay"),
                ["RisesWith"] = new JsonArray("flowLitresPerDay"),
            },
        };
        return kind;
    }

    private static JsonObject Thing(string id, string name, params (string Property, string Type, object Value)[] properties) =>
        Thing(id, name, isKind: false, properties);

    private static JsonObject Thing(string id, string name, bool isKind, params (string Property, string Type, object Value)[] properties)
    {
        var held = new JsonObject();
        foreach (var (property, type, value) in properties)
            held[property] = new JsonObject { ["typeInfo"] = type, ["value"] = JsonValue.Create(value) };
        return new JsonObject
        {
            ["Id"] = id,
            ["Name"] = name,
            ["IsArchetype"] = isKind,
            ["Properties"] = held,
            ["DerivedProperties"] = null,
            ["InheritedOverrides"] = null,
            ["States"] = new JsonArray(),
            ["Relationships"] = new JsonArray(),
        };
    }
}
