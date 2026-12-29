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
        foreach (var feeding in new[] { listed, notListed })
        {
            var feeds = relationships[0]!.DeepClone();
            (feeds["Id"], feeds["SubjectId"], feeds["PredicateId"], feeds["TargetId"]) = (feeding, feeding, HandBuiltModel.Feeds, HandBuiltModel.AsenReservoirId);
            relationships.Add(feeds);
        }

        var used = await UsedByAsync(
            new
            {
                type = "table",
                title = "Running low upstream",
                rows = new { kind = "stateList", state = HandBuiltModel.RunningLow, scope = new { viaPredicate = HandBuiltModel.Feeds, direction = "in" } },
            },
            selected with { RelationshipsJson = relationships.ToJsonString() },
            listedAsRunningLow: [listed]);

        Assert.Contains(HandBuiltModel.Feeds, used);
        Assert.Contains(listed, used);
        Assert.DoesNotContain(notListed, used);
    }

    private static object CapacityOf(string reservoir) => new { kind = "property", thing = reservoir, property = HandBuiltModel.Capacity };

    private static async Task<IReadOnlySet<string>> UsedByAsync(object widget, SelectedThings? model = null, string[]? listedAsRunningLow = null)
    {
        var selected = model ?? HandBuiltModel.Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        things.Single(thing => (string?)thing!["Id"] == HandBuiltModel.ReservoirCapacitiesPageId)!["Properties"]!["specification"]!["value"] =
            JsonSerializer.Serialize(new { title = "Reservoir capacities", sections = new[] { new { widgets = new[] { widget } } } });
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory(new SelectedThings(things.ToJsonString(), selected.RelationshipsJson))
        {
            ReservoirsListedAsRunningLow = listedAsRunningLow ?? [],
        };

        var drawn = await reader.ReadPageToDrawAsync(
            HandBuiltModel.ReservoirCapacitiesPageId, [HandBuiltModel.AsenReservoirId], "en", reads, CancellationToken.None);

        return drawn.ThingsUsed;
    }
}
