using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace vos.Pages.Tests;

public class TheThingsADrawnPageUsesTests
{
    private static readonly object s_rowsOfReservoirs = new { kind = "thingList", archetype = HandBuiltModel.ReservoirKindId };

    [Fact]
    public async Task A_page_that_shows_one_reservoir_uses_that_reservoir_and_its_kind_and_no_other_page_or_reservoir()
    {
        var used = await UsedByAsync(new { type = "kpi", title = "Capacity", value = CapacityOf("$scope") });

        Assert.Contains(HandBuiltModel.ReservoirCapacitiesPageId, used);
        Assert.Contains(HandBuiltModel.AsenReservoirId, used);
        Assert.Contains(HandBuiltModel.ReservoirKindId, used);
        Assert.DoesNotContain(HandBuiltModel.OstraReservoirId, used);
        Assert.DoesNotContain(HandBuiltModel.ReservoirLevelsPageId, used);
    }

    [Fact]
    public async Task A_table_uses_every_reservoir_it_lists()
    {
        var used = await UsedByAsync(new { type = "table", title = "Reservoirs", rows = s_rowsOfReservoirs });

        Assert.Superset(
            new HashSet<string> { HandBuiltModel.AsenReservoirId, HandBuiltModel.OstraReservoirId, HandBuiltModel.SpringReservoirId },
            used.ToHashSet());
    }

    [Fact]
    public async Task A_map_of_places_uses_what_its_sentences_say_and_not_the_places_a_chat_does_not_draw()
    {
        var used = await UsedByAsync(new
        {
            type = "placesMap",
            title = "Where the reservoirs lie",
            outline = new { kind = "value", property = "boundary" },
            places = new[] { new { label = "Reservoir", colour = "#2563eb", rows = s_rowsOfReservoirs, latitudeKey = "latitude", longitudeKey = "longitude" } },
            figures = new[] { new { key = "capacity", value = CapacityOf(HandBuiltModel.OstraReservoirId) } },
            says = new[] { new { reads = "The largest holds {capacity}." } },
        });

        Assert.Contains(HandBuiltModel.OstraReservoirId, used);
        Assert.DoesNotContain(HandBuiltModel.SpringReservoirId, used);
    }

    [Theory]
    [InlineData("shareBoxes")]
    [InlineData("checkList")]
    public async Task A_box_a_person_can_set_on_each_reservoir_uses_the_Thing_that_says_how_the_figure_is_set(string type)
    {
        var used = await UsedByAsync(
            new { type, title = "Losses", rows = s_rowsOfReservoirs, property = HandBuiltModel.LossFraction, labelKey = "name", colourKey = "colour", inForceKey = "included" },
            HandBuiltModel.SelectedWithDeclaredInputs());

        Assert.Contains(HandBuiltModel.LossFractionNameId, used);
    }

    [Fact]
    public async Task A_field_for_a_figure_uses_the_Thing_that_says_how_the_figure_is_set()
    {
        var used = await UsedByAsync(
            new { type = "inputs", title = "Losses", fields = new[] { new { thing = "$scope", property = HandBuiltModel.LossFraction } } },
            HandBuiltModel.SelectedWithDeclaredInputs());

        Assert.Contains(HandBuiltModel.LossFractionNameId, used);
    }

    [Fact]
    public async Task A_field_for_a_choice_uses_what_the_kind_chose_where_the_Thing_itself_chose_nothing()
    {
        var selected = HandBuiltModel.SelectedShowingChangesSincePromotion();
        var relationships = JsonNode.Parse(selected.RelationshipsJson)!.AsArray();
        var chosenByTheKind = relationships[0]!.DeepClone();
        (chosenByTheKind["Id"], chosenByTheKind["SubjectId"], chosenByTheKind["PredicateId"], chosenByTheKind["TargetId"]) =
            ("00000000-0000-4000-8000-000000000903", HandBuiltModel.ReservoirKindId, HandBuiltModel.Feeds, HandBuiltModel.SpringReservoirId);
        relationships.Add(chosenByTheKind);

        var used = await UsedByAsync(
            new
            {
                type = "inputs",
                title = "Downstream",
                fields = new[]
                {
                    new { thing = "$scope", predicate = HandBuiltModel.Feeds, label = "Feeds", choicesFrom = new { kind = "stateList", state = HandBuiltModel.RunningLow } },
                },
            },
            selected with { RelationshipsJson = relationships.ToJsonString() });

        Assert.Contains(HandBuiltModel.SpringReservoirId, used);
    }

    [Fact]
    public async Task A_related_Thing_that_was_not_selected_is_used_only_where_a_list_the_platform_answers_names_it()
    {
        const string listed = "00000000-0000-4000-8000-000000000901";
        const string notListed = "00000000-0000-4000-8000-000000000902";
        var selected = HandBuiltModel.SelectedShowingChangesSincePromotion();
        var relationships = JsonNode.Parse(selected.RelationshipsJson)!.AsArray();
        foreach (var upstream in new[] { listed, notListed })
        {
            var feeds = relationships[0]!.DeepClone();
            (feeds["Id"], feeds["SubjectId"], feeds["PredicateId"], feeds["TargetId"]) = (upstream, upstream, HandBuiltModel.Feeds, HandBuiltModel.AsenReservoirId);
            relationships.Add(feeds);
        }

        var handed = await HandedForAsync(
            new
            {
                type = "table",
                title = "Running low upstream",
                rows = new { kind = "stateList", state = HandBuiltModel.RunningLow, scope = new { viaPredicate = HandBuiltModel.Feeds, direction = "in" } },
            },
            selected with { RelationshipsJson = relationships.ToJsonString() },
            listedAsRunningLow: [listed]);

        var feeding = handed.Relationships.EnumerateArray()
            .Where(relationship => relationship.GetProperty("PredicateId").GetString() == HandBuiltModel.Feeds)
            .Select(relationship => relationship.GetProperty("SubjectId").GetString())
            .ToList();
        Assert.Contains(listed, feeding);
        Assert.DoesNotContain(notListed, feeding);
    }

    [Fact]
    public async Task A_property_the_page_does_not_look_up_is_not_handed_over_and_one_the_kind_holds_is()
    {
        var handed = await HandedForAsync(new { type = "kpi", title = "Losses", value = LossOf("$scope") });

        Assert.Empty(PropertiesOf(handed, HandBuiltModel.AsenReservoirId));
        Assert.Equal([HandBuiltModel.LossFraction], PropertiesOf(handed, HandBuiltModel.ReservoirKindId));
        Assert.Empty(NamesIn(ThingIn(handed, HandBuiltModel.ReservoirKindId), "DerivedProperties"));
    }

    [Fact]
    public async Task The_working_of_a_figure_takes_its_definition_and_what_the_definition_reads()
    {
        var handed = await HandedForAsync(new
        {
            type = "working",
            title = "Usable",
            rows = new[]
            {
                new
                {
                    label = "Usable",
                    value = new { kind = "property", thing = "$scope", property = HandBuiltModel.UsableCapacity },
                    working = new { kind = "working", thing = "$scope", property = HandBuiltModel.UsableCapacity },
                },
            },
        });

        Assert.Equal([HandBuiltModel.UsableCapacity], NamesIn(ThingIn(handed, HandBuiltModel.ReservoirKindId), "DerivedProperties"));
        Assert.Equal([HandBuiltModel.LossFraction], PropertiesOf(handed, HandBuiltModel.ReservoirKindId));
        Assert.Equal([HandBuiltModel.Capacity], PropertiesOf(handed, HandBuiltModel.AsenReservoirId));
    }

    [Fact]
    public async Task A_value_stored_against_the_kind_is_handed_over_where_it_is_looked_up()
    {
        var model = ChangedBy(things => Held(things, HandBuiltModel.AsenReservoirId)["InheritedOverrides"] = new JsonObject
        {
            [HandBuiltModel.ReservoirKindId] = new JsonObject
            {
                ["SourceId"] = HandBuiltModel.ReservoirKindId,
                ["SourceName"] = "Reservoir",
                ["Properties"] = new JsonObject { [HandBuiltModel.LossFraction] = Stated("vos.Double", 0.2), ["depthMetres"] = Stated("vos.Double", 4) },
                ["Inherited"] = null,
            },
        });

        var handed = await HandedForAsync(new { type = "kpi", title = "Losses", value = LossOf("$scope") }, model);

        var stored = ThingIn(handed, HandBuiltModel.AsenReservoirId).GetProperty("InheritedOverrides").GetProperty(HandBuiltModel.ReservoirKindId);
        Assert.Equal([HandBuiltModel.LossFraction], NamesIn(stored, "Properties"));
    }

    [Fact]
    public async Task A_row_is_handed_the_properties_the_table_names_and_no_other()
    {
        var model = ChangedBy(things => Held(things, HandBuiltModel.OstraReservoirId)["Properties"]!["depthMetres"] = Stated("vos.Double", 4));

        var handed = await HandedForAsync(
            new { type = "table", title = "Reservoirs", columns = new[] { new { key = HandBuiltModel.Capacity, label = "Capacity" } }, rows = s_rowsOfReservoirs }, model);

        Assert.Equal([HandBuiltModel.Capacity], PropertiesOf(handed, HandBuiltModel.OstraReservoirId));
        Assert.Empty(PropertiesOf(handed, HandBuiltModel.ReservoirKindId));
    }

    [Fact]
    public async Task A_check_list_takes_the_words_of_each_group_it_lists()
    {
        const string group = HandBuiltModel.RoleKindId;
        var model = ChangedBy(things =>
        {
            Held(things, HandBuiltModel.OstraReservoirId)["Properties"]!["group"] = Stated("vos.String", group);
            Held(things, group)["Properties"]!["wording"] = Stated("vos.String", """{"en":"Fed by a spring"}""");
            Held(things, group)["Properties"]!["depthMetres"] = Stated("vos.Double", 4);
        });

        var handed = await HandedForAsync(
            new
            {
                type = "checkList", title = "Losses", rows = s_rowsOfReservoirs, property = HandBuiltModel.LossFraction, labelKey = "name", inForceKey = "included",
                groupKey = "group", groups = new[] { group },
            },
            model);

        Assert.Equal(["wording"], PropertiesOf(handed, group));
    }

    [Fact]
    public async Task A_list_with_detail_takes_what_each_of_its_rows_lists()
    {
        const string tank = "00000000-0000-4000-8000-000000000905";
        var selected = HandBuiltModel.SelectedShowingChangesSincePromotion();
        var relationships = JsonNode.Parse(selected.RelationshipsJson)!.AsArray();
        var isPredicate = (string)relationships[0]!["PredicateId"]!;
        foreach (var (subject, predicate, target) in new[]
                 {
                     (tank, isPredicate, HandBuiltModel.TankKindId), (HandBuiltModel.OstraReservoirId, HandBuiltModel.Feeds, tank),
                 })
        {
            var added = relationships[0]!.DeepClone();
            (added["Id"], added["SubjectId"], added["PredicateId"], added["TargetId"]) =
                ($"00000000-0000-4000-9000-{relationships.Count:D12}", subject, predicate, target);
            relationships.Add(added);
        }
        var model = ChangedBy(things =>
        {
            foreach (var (like, id) in new[] { (HandBuiltModel.ReservoirKindId, HandBuiltModel.TankKindId), (HandBuiltModel.SpringReservoirId, tank) })
            {
                var added = Held(things, like).DeepClone();
                added["Id"] = id;
                things.Add(added);
            }
        }, selected with { RelationshipsJson = relationships.ToJsonString() });

        var handed = await HandedForAsync(
            new
            {
                type = "listDetail",
                title = "Reservoirs",
                rows = s_rowsOfReservoirs,
                label = new { key = "name" },
                detail = new[]
                {
                    new
                    {
                        rows = new { kind = "thingList", archetype = HandBuiltModel.TankKindId, via = new[] { new { predicate = HandBuiltModel.Feeds } } },
                        nameKey = "name", lines = new[] { new { key = HandBuiltModel.Capacity } },
                    },
                },
            },
            model);

        Assert.Equal([HandBuiltModel.Capacity], PropertiesOf(handed, tank));
    }

    [Theory]
    [InlineData("de", "de")]
    [InlineData("de-AT", "de")]
    [InlineData("it", "en")]
    public async Task Words_are_handed_over_in_the_language_asked_for_and_in_English_where_there_are_none(string asked, string handedIn)
    {
        var model = ChangedBy(things =>
            Held(things, HandBuiltModel.LossFractionNameId)["Properties"]!["wording"] = Stated("vos.String", """{"en":"Losses","de":"Verluste","fr":"Pertes"}"""),
            HandBuiltModel.SelectedWithDeclaredInputs());

        var handed = await HandedForAsync(
            new { type = "inputs", title = "Losses", fields = new[] { new { thing = "$scope", property = HandBuiltModel.LossFraction } } }, model, language: asked);

        var words = ThingIn(handed, HandBuiltModel.LossFractionNameId).GetProperty("Properties").GetProperty("wording").GetProperty("value").GetString()!;
        Assert.Equal([handedIn], JsonDocument.Parse(words).RootElement.EnumerateObject().Select(word => word.Name));
    }

    [Theory]
    [InlineData("en", new string[0])]
    [InlineData("de", new[] { "de" })]
    [InlineData("de-AT", new[] { "de", "de-AT" })]
    public async Task A_page_is_handed_over_with_its_translations_into_the_language_asked_for(string asked, string[] handedIn)
    {
        var translations = new Dictionary<string, object>
        {
            ["de"] = new { Losses = "Verluste" }, ["de-AT"] = new { Losses = "Verlust" }, ["fr"] = new { Losses = "Pertes" },
        };

        var handed = await HandedForAsync(new { type = "kpi", title = "Losses", value = LossOf("$scope") }, language: asked, translations: translations);

        var page = ThingIn(handed, HandBuiltModel.ReservoirCapacitiesPageId).GetProperty("Properties").GetProperty("specification").GetProperty("value").GetString()!;
        var description = JsonDocument.Parse(page).RootElement;
        Assert.Equal("Losses", description.GetProperty("sections")[0].GetProperty("widgets")[0].GetProperty("title").GetString());
        Assert.Equal(handedIn, description.GetProperty("translations").EnumerateObject().Select(translated => translated.Name));
    }

    [Fact]
    public async Task Of_the_ranges_of_a_Thing_those_the_page_names_are_handed_over_in_the_language_asked_for()
    {
        const string words = """{"en":"The water is low","de":"Das Wasser steht tief"}""";
        const string path = $"/api/things/{HandBuiltModel.AsenReservoirId}/ranges";
        var ranges = JsonSerializer.Serialize(new
        {
            ThingId = HandBuiltModel.AsenReservoirId,
            ThingName = "Åsen reservoir",
            OwnRanges = new[] { new { Name = "Overflowing", Wording = words } },
            InheritedRanges = new[]
            {
                new
                {
                    SourceId = HandBuiltModel.ReservoirKindId, SourceName = "Reservoir", Ranges = new[] { new { Name = "Frozen", Wording = words } },
                    Inherited = new[]
                    {
                        new
                        {
                            SourceId = HandBuiltModel.RoleKindId, SourceName = "Water",
                            Ranges = new[] { new { Name = HandBuiltModel.RunningLow, Wording = words }, new { Name = "Leaking", Wording = words } }, Inherited = Array.Empty<object>(),
                        },
                    },
                },
            },
        });

        var handed = await HandedForAsync(
            new
            {
                type = "verdict",
                title = "Water",
                rows = new[] { new { label = "Water", verdicts = new { kind = "verdict", thing = "$scope", states = new[] { new { state = HandBuiltModel.RunningLow } } } } },
            },
            listedAsRunningLow: [HandBuiltModel.AsenReservoirId], getAnswers: new() { [path] = ranges }, language: "de");

        var answer = Assert.Single(handed.Ranges, answered => answered.Key == path).Value;
        Assert.Contains(HandBuiltModel.RunningLow, answer);
        Assert.Contains("Das Wasser steht tief", answer);
        Assert.All(new[] { "Overflowing", "Frozen", "Leaking", "The water is low" }, left => Assert.DoesNotContain(left, answer));
    }

    [Fact]
    public async Task A_Thing_and_a_relationship_are_handed_over_with_only_the_fields_a_view_reads()
    {
        var handed = await HandedForAsync(new { type = "table", title = "Reservoirs", rows = s_rowsOfReservoirs });

        Assert.All(handed.Things.EnumerateArray(), thing =>
            Assert.Subset(new HashSet<string> { "Id", "Name", "IsArchetype", "Properties", "DerivedProperties", "InheritedOverrides" }, FieldsOf(thing)));
        Assert.All(handed.Relationships.EnumerateArray(), relationship =>
            Assert.Subset(new HashSet<string> { "Id", "Name", "SubjectId", "PredicateId", "TargetId", "Properties" }, FieldsOf(relationship)));
    }

    private static object CapacityOf(string reservoir) => new { kind = "property", thing = reservoir, property = HandBuiltModel.Capacity };

    private static object LossOf(string reservoir) => new { kind = "property", thing = reservoir, property = HandBuiltModel.LossFraction };

    private static JsonObject Stated(string type, JsonNode value) => new() { ["typeInfo"] = type, ["value"] = value };

    private static JsonNode Held(JsonArray things, string id) => things.Single(thing => (string?)thing!["Id"] == id)!;

    private static SelectedThings ChangedBy(Action<JsonArray> change, SelectedThings? model = null)
    {
        var selected = model ?? HandBuiltModel.Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        change(things);
        return selected with { ThingsJson = things.ToJsonString() };
    }

    private static HashSet<string> FieldsOf(JsonElement held) => held.EnumerateObject().Select(field => field.Name).ToHashSet();

    private static IEnumerable<string> NamesIn(JsonElement held, string field) =>
        held.TryGetProperty(field, out var named) ? named.EnumerateObject().Select(one => one.Name) : [];

    private static JsonElement ThingIn(DrawnFrom handed, string id) =>
        handed.Things.EnumerateArray().Single(thing => thing.GetProperty("Id").GetString() == id);

    private static IEnumerable<string> PropertiesOf(DrawnFrom handed, string id) => NamesIn(ThingIn(handed, id), "Properties");

    private static async Task<IReadOnlySet<string>> UsedByAsync(object widget, SelectedThings? model = null) =>
        (await HandedForAsync(widget, model)).Things.EnumerateArray().Select(thing => thing.GetProperty("Id").GetString()!).ToHashSet();

    private static async Task<DrawnFrom> HandedForAsync(
        object widget, SelectedThings? model = null, string[]? listedAsRunningLow = null, Dictionary<string, string>? getAnswers = null,
        string language = "en", Dictionary<string, object>? translations = null)
    {
        var selected = ChangedBy(things =>
            Held(things, HandBuiltModel.ReservoirCapacitiesPageId)["Properties"]!["specification"]!["value"] = JsonSerializer.Serialize(
                new { title = "Reservoir capacities", sections = new[] { new { widgets = new[] { widget } } }, translations = translations ?? [] }),
            model);
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory(selected) { ReservoirsListedAsRunningLow = listedAsRunningLow ?? [], GetAnswers = getAnswers ?? [] };

        var page = await reader.ReadPageToDrawAsync(
            HandBuiltModel.ReservoirCapacitiesPageId, [HandBuiltModel.AsenReservoirId], language, reads, CancellationToken.None);

        return page.From;
    }
}
