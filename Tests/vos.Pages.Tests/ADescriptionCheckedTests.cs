using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace vos.Pages.Tests;

public class ADescriptionCheckedTests
{
    private const string PageName = "Reservoir watch";
    private const string Operator = "operator";
    private const string English = "en";
    private static readonly CancellationToken s_none = CancellationToken.None;

    [Fact]
    public async Task A_kind_the_model_does_not_hold_and_a_property_its_kind_does_not_hold_are_refused_by_name()
    {
        using var reader = new PageReader();
        var description = Described(
            new { type = "table", title = "Every basin", visibleRows = 5, columns = new object[] { new { key = "name", label = "Basin" } }, rows = new { kind = "thingList", archetype = "Basin" } },
            new { type = "kpi", title = "Silt", value = new { kind = "aggregate", archetype = HandBuiltModel.ReservoirKindId, reduction = "sum", property = "siltDepthMetres" } },
            new { type = "kpi", title = "Usable", value = new { kind = "aggregate", archetype = HandBuiltModel.ReservoirKindId, reduction = "sum", property = HandBuiltModel.UsableCapacity } });

        var answer = await CheckedAsync(reader, description, new ReadsAnsweredFromMemory());

        Assert.Equal<(string, string?, string?)[]>(
            [("namesAnUnknownKind", "Basin", "Every basin"), ("namesAnUnknownProperty", "siltDepthMetres", "Silt")],
            Found(answer, "refusals"));
        Assert.False(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task A_predicate_and_a_state_the_model_does_not_hold_are_refused_by_name_after_one_read_of_the_kinds_states()
    {
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory();
        var description = Described(
            new { type = "kpi", title = "Running dry", value = new { kind = "stateCount", state = "RunningDry", archetype = HandBuiltModel.ReservoirKindId } },
            new { type = "kpi", title = "Running low", value = new { kind = "stateCount", state = HandBuiltModel.RunningLow, archetype = HandBuiltModel.ReservoirKindId } },
            new { type = "kpi", title = "Draining", value = new { kind = "aggregate", archetype = HandBuiltModel.ReservoirKindId, reduction = "count", scope = new { viaPredicate = "drainsInto" } } });

        var answer = await CheckedAsync(reader, description, reads);

        Assert.Equal<(string, string?, string?)[]>(
            [("namesAnUnknownState", "RunningDry", "Running dry"), ("namesAnUnknownPredicate", "drainsInto", "Draining")],
            Found(answer, "refusals"));
        Assert.Equal($"/api/things/{HandBuiltModel.ReservoirKindId}/ranges", Assert.Single(reads.Got));
    }

    [Fact]
    public async Task Only_the_pages_and_the_kinds_and_relationship_types_a_description_names_are_asked_for_by_identifier_and_no_Thing_of_a_kind()
    {
        const string DrainsIntoId = "00000000-0000-4000-8000-0000000000d1";
        const string StoreKindId = "00000000-0000-4000-8000-0000000000d2";
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory();
        var description = Described(
            new { type = "table", title = "Every reservoir", visibleRows = 5, columns = new object[] { new { key = "name", label = "Reservoir" } }, rows = new { kind = "thingList", archetype = HandBuiltModel.ReservoirKindId } },
            new { type = "kpi", title = "Draining", value = new { kind = "aggregate", archetype = HandBuiltModel.ReservoirKindId, reduction = "count", scope = new { viaPredicate = DrainsIntoId } } },
            new { type = "kpi", title = "Stored", value = new { kind = "aggregate", archetype = HandBuiltModel.ReservoirKindId, reduction = "sum", property = $"{{{StoreKindId}}}.{HandBuiltModel.Capacity}" } },
            new { type = "kpi", title = "Every basin", value = new { kind = "aggregate", archetype = "Basin", reduction = "count" } });

        await CheckedAsync(reader, description, reads);

        var selector = JsonDocument.Parse(Assert.Single(reads.Selectors)).RootElement;
        var ids = selector.GetProperty("ids").EnumerateArray().Select(id => id.GetString()).ToArray();
        Assert.Contains(HandBuiltModel.ReservoirKindId, ids);
        Assert.Contains(DrainsIntoId, ids);
        Assert.Contains(StoreKindId, ids);
        Assert.DoesNotContain("Basin", ids);
        Assert.Equal(["is", "binds"], selector.GetProperty("names").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal([HandBuiltModel.PageRoleId], selector.GetProperty("boundTypes").EnumerateArray().Select(role => role.GetString()));
        Assert.False(selector.TryGetProperty("types", out _));
        Assert.False(selector.TryGetProperty("typeIds", out _));
        Assert.False(selector.TryGetProperty("traverse", out _));
    }

    [Fact]
    public async Task A_text_that_cannot_be_read_as_a_page_description_is_refused_in_words_before_anything_is_read()
    {
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory();

        Task<PageNotReadException> RefusedAsync(string description) =>
            Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckDescriptionAsync(PageName, description, null, English, reads, s_none));

        var notJson = await RefusedAsync("{ this is not a page description");
        var unknownWidget = await RefusedAsync(Described(new { type = "gauge", title = "Level" }));
        var unknownBinding = await RefusedAsync(Described(new { type = "kpi", title = "Level", value = new { kind = "thingsList", archetype = HandBuiltModel.ReservoirKindId } }));
        var tableWithoutColumns = await RefusedAsync(
            Described(new { type = "table", title = "Every reservoir", visibleRows = 5, rows = new { kind = "thingList", archetype = HandBuiltModel.ReservoirKindId } }));
        var withoutATitle = await RefusedAsync("""{ "icon": "droplet", "sections": [] }""");
        var sectionWithoutWidgets = await RefusedAsync($$"""{ "title": "{{PageName}}", "sections": [{ "title": "Watch" }] }""");
        var sectionThatIsNothing = await RefusedAsync($$"""{ "title": "{{PageName}}", "sections": [null] }""");
        var widgetThatIsNothing = await RefusedAsync($$"""{ "title": "{{PageName}}", "sections": [{ "title": "Watch", "widgets": [null] }] }""");

        Assert.StartsWith("The description cannot be read as a page", notJson.Message, StringComparison.Ordinal);
        Assert.Contains("\"gauge\"", unknownWidget.Message, StringComparison.Ordinal);
        Assert.Contains("\"thingsList\"", unknownBinding.Message, StringComparison.Ordinal);
        Assert.StartsWith("The description cannot be read as a page", tableWithoutColumns.Message, StringComparison.Ordinal);
        Assert.EndsWith("it has no title.", withoutATitle.Message, StringComparison.Ordinal);
        Assert.EndsWith("a section holds no list of widgets.", sectionWithoutWidgets.Message, StringComparison.Ordinal);
        Assert.EndsWith("a section holds no list of widgets.", sectionThatIsNothing.Message, StringComparison.Ordinal);
        Assert.EndsWith("is not a type of widget.", widgetThatIsNothing.Message, StringComparison.Ordinal);
        Assert.Empty(reads.Selectors);
    }

    [Fact]
    public async Task A_description_is_not_checked_where_the_states_of_a_kind_it_names_cannot_be_read()
    {
        using var reader = new PageReader();
        var description = Described(new { type = "kpi", title = "Bound", value = new { kind = "stateCount", state = "Bound", archetype = HandBuiltModel.RoleKindId } });

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckDescriptionAsync(PageName, description, null, English, new ReadsAnsweredFromMemory(), s_none));

        Assert.Equal("The states of the kind \"Role\" could not be read, so the description was not checked.", refused.Message);
    }

    [Fact]
    public async Task A_warning_does_not_refuse_the_description_and_is_answered()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, Described(new { type = "kpi", title = "Not bound yet" }), new ReadsAnsweredFromMemory());

        Assert.Empty(Found(answer, "refusals"));
        Assert.Equal<(string, string?, string?)[]>([("widgetBoundToNothing", (string?)null, "Not bound yet")], Found(answer, "warnings"));
        Assert.True(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task The_description_answered_for_a_new_page_carries_the_designers_mark_and_everything_it_was_sent()
    {
        using var reader = new PageReader();
        var sent = Described(new { type = "kpi", title = "Reservoirs", value = new { kind = "aggregate", archetype = HandBuiltModel.ReservoirKindId, reduction = "count" } });

        var answer = await CheckedAsync(reader, sent, new ReadsAnsweredFromMemory());

        var composed = JsonNode.Parse(answer.GetProperty("description").GetString()!)!.AsObject();
        Assert.True((bool)composed["designed"]!);
        composed.Remove("designed");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(sent), composed));
    }

    [Fact]
    public async Task A_ranking_by_a_text_is_refused_where_a_Thing_held_shows_the_text()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, s_rankedByOperator, new ReadsAnsweredFromMemory(WithAnOperator(shownByAThing: true)));

        Assert.Equal<(string, string?, string?)[]>([("comparedPropertyIsNotANumber", Operator, "By operator")], Found(answer, "refusals"));
    }

    [Theory]
    [InlineData("vos.String")]
    [InlineData("vos.DateTime")]
    public async Task A_ranking_by_a_property_declared_as_not_a_number_is_refused_where_only_the_kinds_declaration_is_held(string declaredType)
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, s_rankedByOperator, new ReadsAnsweredFromMemory(WithAnOperator(shownByAThing: false, declaredType)));

        Assert.Equal<(string, string?, string?)[]>([("comparedPropertyIsNotANumber", Operator, "By operator")], Found(answer, "refusals"));
    }

    [Fact]
    public async Task A_finding_is_answered_with_the_designers_sentence_in_the_language_asked()
    {
        using var reader = new PageReader();
        var description = Described(new { type = "kpi", title = "Every basin", value = new { kind = "aggregate", archetype = "Basin", reduction = "count" } });

        var inEnglish = await CheckedAsync(reader, description, new ReadsAnsweredFromMemory());
        var inGerman = await CheckedAsync(reader, description, new ReadsAnsweredFromMemory(), "de");

        Assert.Equal(["Names the kind “Basin”, which the model does not declare."], Sentences(inEnglish, "refusals"));
        Assert.Equal(["Benennt die Art „Basin“, die das Modell nicht erklärt."], Sentences(inGerman, "refusals"));
        Assert.Equal<(string, string?, string?)[]>(Found(inEnglish, "refusals"), Found(inGerman, "refusals"));
    }

    [Fact]
    public async Task A_warning_carries_its_sentence_too()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, Described(new { type = "kpi", title = "Not bound yet" }), new ReadsAnsweredFromMemory());

        Assert.Equal(["A widget is bound to nothing and draws a placeholder."], Sentences(answer, "warnings"));
    }

    [Fact]
    public async Task A_language_without_words_answers_the_sentence_in_the_base_language()
    {
        using var reader = new PageReader();
        var description = Described(new { type = "kpi", title = "Every basin", value = new { kind = "aggregate", archetype = "Basin", reduction = "count" } });

        var answer = await CheckedAsync(reader, description, new ReadsAnsweredFromMemory(), "tlh");

        Assert.Equal(["Names the kind “Basin”, which the model does not declare."], Sentences(answer, "refusals"));
    }

    [Fact]
    public async Task A_regional_language_answers_the_sentence_in_its_language()
    {
        using var reader = new PageReader();
        var description = Described(new { type = "kpi", title = "Every basin", value = new { kind = "aggregate", archetype = "Basin", reduction = "count" } });

        var answer = await CheckedAsync(reader, description, new ReadsAnsweredFromMemory(), "de-AT");

        Assert.Equal(["Benennt die Art „Basin“, die das Modell nicht erklärt."], Sentences(answer, "refusals"));
    }

    [Fact]
    public async Task A_kind_is_checked_by_its_identifier_where_a_role_of_the_same_name_comes_first()
    {
        using var reader = new PageReader();
        var description = Described(
            new { type = "table", title = "Every reservoir", visibleRows = 5, columns = new object[] { new { key = "name", label = "Reservoir" } }, rows = new { kind = "thingList", archetype = HandBuiltModel.ReservoirKindId } },
            new { type = "kpi", title = "Usable", value = new { kind = "aggregate", archetype = HandBuiltModel.ReservoirKindId, reduction = "sum", property = HandBuiltModel.UsableCapacity } });

        var answer = await CheckedAsync(reader, description, new ReadsAnsweredFromMemory(WithARoleNamedReservoirFirst()));

        Assert.Empty(Found(answer, "refusals"));
    }

    [Fact]
    public async Task A_name_is_written_in_the_sentence_as_it_was_sent()
    {
        using var reader = new PageReader();
        var description = Described(new { type = "kpi", title = "Pumps", value = new { kind = "aggregate", archetype = "Pump & <valve>", reduction = "count" } });

        var answer = await CheckedAsync(reader, description, new ReadsAnsweredFromMemory());

        Assert.Equal(["Names the kind “Pump & <valve>”, which the model does not declare."], Sentences(answer, "refusals"));
    }

    private static readonly string s_rankedByOperator = JsonSerializer.Serialize(new
    {
        title = PageName,
        icon = "droplet",
        compare = new { label = "Reservoir", archetype = HandBuiltModel.ReservoirKindId },
        sections = new object[]
        {
            new
            {
                title = "Watch",
                widgets = new object[]
                {
                    new { type = "leaderboard", title = "By operator", entities = new { kind = "compareEntities", properties = new[] { Operator } }, metrics = Array.Empty<object>() },
                },
            },
        },
    });

    private static SelectedThings WithAnOperator(bool shownByAThing, string declaredType = "vos.String")
    {
        var selected = HandBuiltModel.Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        JsonNode PropertiesOf(string id) => things.Single(thing => (string?)thing!["Id"] == id)!["Properties"]!;
        PropertiesOf(HandBuiltModel.ReservoirKindId)[Operator] = new JsonObject { ["typeInfo"] = declaredType, ["value"] = null };
        if (shownByAThing)
            foreach (var reservoir in new[] { HandBuiltModel.AsenReservoirId, HandBuiltModel.OstraReservoirId, HandBuiltModel.SpringReservoirId })
                PropertiesOf(reservoir)[Operator] = new JsonObject { ["typeInfo"] = "vos.String", ["value"] = "Northern water board" };
        return new SelectedThings(things.ToJsonString(), selected.RelationshipsJson);
    }

    private static SelectedThings WithARoleNamedReservoirFirst()
    {
        var selected = HandBuiltModel.Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        var role = things.Single(thing => (string?)thing!["Id"] == HandBuiltModel.PageRoleId)!.DeepClone();
        role["Id"] = "00000000-0000-4000-8000-000000000301";
        role["Name"] = "Reservoir";
        things.Insert(0, role);
        return new SelectedThings(things.ToJsonString(), selected.RelationshipsJson);
    }

    private static string Described(params object[] widgets) => JsonSerializer.Serialize(new
    {
        title = PageName,
        icon = "droplet",
        sections = new object[] { new { title = "Watch", widgets } },
    });

    private static async Task<JsonElement> CheckedAsync(PageReader reader, string description, ReadsAnsweredFromMemory reads, string language = English) =>
        JsonDocument.Parse(await reader.CheckDescriptionAsync(PageName, description, null, language, reads, s_none)).RootElement;

    private static IEnumerable<string?> Sentences(JsonElement answer, string severity) =>
        answer.GetProperty(severity).EnumerateArray().Select(finding => finding.GetProperty("sentence").GetString());

    private static (string Code, string? Named, string? Widget)[] Found(JsonElement answer, string severity) =>
        [.. answer.GetProperty(severity).EnumerateArray().Select(finding => (
            finding.GetProperty("code").GetString()!,
            finding.TryGetProperty("named", out var named) ? named.GetString() : null,
            finding.TryGetProperty("widget", out var widget) ? widget.GetString() : null))];
}
