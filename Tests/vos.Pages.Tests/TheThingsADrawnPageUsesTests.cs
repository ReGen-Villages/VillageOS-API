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

    private static object CapacityOf(string reservoir) => new { kind = "property", thing = reservoir, property = HandBuiltModel.Capacity };

    private static async Task<IReadOnlySet<string>> UsedByAsync(object widget)
    {
        var selected = HandBuiltModel.Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        things.Single(thing => (string?)thing!["Id"] == HandBuiltModel.ReservoirCapacitiesPageId)!["Properties"]!["specification"]!["value"] =
            JsonSerializer.Serialize(new { title = "Reservoir capacities", sections = new[] { new { widgets = new[] { widget } } } });
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory(new SelectedThings(things.ToJsonString(), selected.RelationshipsJson));

        var drawn = await reader.ReadPageToDrawAsync(
            HandBuiltModel.ReservoirCapacitiesPageId, [HandBuiltModel.AsenReservoirId], "en", reads, CancellationToken.None);

        return drawn.ThingsUsed;
    }
}
