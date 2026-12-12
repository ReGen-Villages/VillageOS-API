using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace vos.Pages.Tests;

public class ADescriptionCheckedAgainstThePublishedPagesTests
{
    private const string NewName = "Reservoir watch";
    private const string NewTitle = "Reservoirs at a glance";
    private const string SeededName = "Reservoir capacities";
    private const string AssistantsPageId = "00000000-0000-4000-8000-000000000105";
    private const string AssistantsPageName = "Spring watch";
    private const string AssistantsPageTitle = "Springs at a glance";
    private const string AssistantsPageIcon = "waves";
    private const string PageKindId = "00000000-0000-4000-8000-000000000013";
    private const string IsId = "00000000-0000-4000-8000-000000000001";
    private const string English = "en";
    private static readonly CancellationToken s_none = CancellationToken.None;

    [Fact]
    public async Task A_new_page_under_a_name_and_a_title_no_page_holds_is_answered_with_its_name_and_the_kind_a_page_is_made_of()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, NewName, Described(NewTitle), replaces: null);

        Assert.Empty(Found(answer));
        Assert.Equal(NewName, answer.GetProperty("name").GetString());
        Assert.Equal(PageKindId, answer.GetProperty("pageKind").GetString());
        Assert.Equal(IsId, answer.GetProperty("isPredicate").GetString());
        Assert.False(answer.TryGetProperty("replaces", out _));
        Assert.False(answer.TryGetProperty("alreadyPublished", out _));
        Assert.True(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task A_name_sent_with_spaces_around_it_is_answered_and_compared_without_them()
    {
        using var reader = new PageReader();

        var kept = await CheckedAsync(reader, $"  {NewName} ", Described(NewTitle), replaces: null);
        var held = await CheckedAsync(reader, $" {AssistantsPageName}  ", Described(NewTitle), replaces: null);

        Assert.Equal(NewName, kept.GetProperty("name").GetString());
        Assert.Empty(Found(kept));
        Assert.Equal<(string, string?)[]>([("nameOrTitleHeldByAPage", AssistantsPageName)], Found(held));
    }

    [Fact]
    public async Task A_new_page_under_the_name_of_a_published_page_is_refused_naming_that_page()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, AssistantsPageName, Described(NewTitle), replaces: null);

        Assert.Equal<(string, string?)[]>([("nameOrTitleHeldByAPage", AssistantsPageName)], Found(answer));
        Assert.Equal(
            ["The page “Spring watch” already carries this name or title."],
            answer.GetProperty("refusals").EnumerateArray().Select(finding => finding.GetProperty("sentence").GetString()));
        Assert.False(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task A_name_or_a_title_another_page_holds_as_its_name_or_its_title_is_refused_naming_that_page()
    {
        using var reader = new PageReader();

        var nameHeldAsATitle = await CheckedAsync(reader, AssistantsPageTitle, Described(NewTitle), replaces: null);
        var titleHeldAsAName = await CheckedAsync(reader, NewName, Described(SeededName), replaces: null);
        var titleHeldAsATitle = await CheckedAsync(reader, NewName, Described(AssistantsPageTitle), replaces: null);
        var nameOfAPageThatCannotBeRead = await CheckedAsync(reader, "Catchment inflow", Described(NewTitle), replaces: null);

        Assert.Equal<(string, string?)[]>([("nameOrTitleHeldByAPage", AssistantsPageName)], Found(nameHeldAsATitle));
        Assert.Equal<(string, string?)[]>([("nameOrTitleHeldByAPage", SeededName)], Found(titleHeldAsAName));
        Assert.Equal<(string, string?)[]>([("nameOrTitleHeldByAPage", AssistantsPageName)], Found(titleHeldAsATitle));
        Assert.Equal<(string, string?)[]>([("nameOrTitleHeldByAPage", "Catchment inflow")], Found(nameOfAPageThatCannotBeRead));
    }

    [Theory]
    [InlineData(AssistantsPageId)]
    [InlineData(AssistantsPageName)]
    public async Task A_page_named_in_replaces_by_its_identifier_or_its_name_keeps_its_name_its_title_and_its_icon(string replaces)
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, name: null, Described(AssistantsPageTitle, AssistantsPageIcon), replaces);

        Assert.Empty(Found(answer));
        Assert.Equal(AssistantsPageName, answer.GetProperty("name").GetString());
        Assert.Equal(AssistantsPageId, answer.GetProperty("replaces").GetProperty("id").GetString());
        Assert.Equal(AssistantsPageName, answer.GetProperty("replaces").GetProperty("name").GetString());
        Assert.True(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task A_page_that_replaces_one_under_that_pages_own_name_is_checked_as_with_the_name_left_out()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, AssistantsPageName, Described(NewTitle), AssistantsPageName);

        Assert.Empty(Found(answer));
        Assert.Equal(AssistantsPageId, answer.GetProperty("replaces").GetProperty("id").GetString());
    }

    [Fact]
    public async Task A_page_that_replaces_one_is_refused_with_a_title_or_an_icon_another_page_holds()
    {
        using var reader = new PageReader();
        var model = WithAPublishedPage(AssistantsPage("00000000-0000-4000-8000-000000000106", "Gate watch", "Gates at a glance", "door-open"));

        var title = await CheckedAsync(reader, name: null, Described(SeededName, AssistantsPageIcon), AssistantsPageName, model);
        var icon = await CheckedAsync(reader, name: null, Described(AssistantsPageTitle, "door-open"), AssistantsPageName, model);

        Assert.Equal<(string, string?)[]>([("nameOrTitleHeldByAPage", SeededName)], Found(title));
        Assert.Equal<(string, string?)[]>([("iconAlreadyTaken", "door-open")], Found(icon));
    }

    [Fact]
    public async Task Replacing_a_page_the_seed_published_is_refused_naming_that_page()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, name: null, Described(SeededName), SeededName);

        Assert.Equal<(string, string?)[]>([("replacesAPageTheSeedPublished", SeededName)], Found(answer));
        Assert.Equal(
            ["The page “Reservoir capacities” is the seed’s and is not replaced; publish under a new name."],
            answer.GetProperty("refusals").EnumerateArray().Select(finding => finding.GetProperty("sentence").GetString()));
        Assert.False(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task Another_name_with_replaces_and_a_page_replaces_does_not_name_and_a_new_page_without_a_name_are_refused_in_words()
    {
        using var reader = new PageReader();

        Task<PageNotReadException> RefusedAsync(string? name, string? replaces) =>
            Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckDescriptionAsync(name, Described(NewTitle), replaces, English, Reads(), s_none));

        var anotherName = await RefusedAsync(NewName, AssistantsPageName);
        var noSuchPage = await RefusedAsync(null, "Tide watch");
        var noName = await RefusedAsync(null, null);
        var blankName = await RefusedAsync("  ", null);

        Assert.Equal("With replaces the page keeps its name; leave name out.", anotherName.Message);
        Assert.Equal("No page is published as \"Tide watch\", so there is nothing for replaces to name.", noSuchPage.Message);
        Assert.Equal("A new page needs a name.", noName.Message);
        Assert.Equal("A new page needs a name.", blankName.Message);
    }

    [Fact]
    public async Task The_same_name_and_the_same_description_as_a_published_page_is_answered_as_already_published()
    {
        using var reader = new PageReader();
        var sameValuesInAnotherOrder = $$"""{ "sections": [{ "widgets": [], "title": "Watch" }], "icon": "{{AssistantsPageIcon}}", "title": "{{AssistantsPageTitle}}" }""";

        var answer = await CheckedAsync(reader, AssistantsPageName, sameValuesInAnotherOrder, replaces: null);

        Assert.Empty(Found(answer));
        Assert.Equal(AssistantsPageId, answer.GetProperty("alreadyPublished").GetProperty("id").GetString());
        Assert.Equal(AssistantsPageName, answer.GetProperty("alreadyPublished").GetProperty("name").GetString());
        Assert.False(answer.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task The_same_name_with_another_description_is_not_already_published()
    {
        using var reader = new PageReader();

        var answer = await CheckedAsync(reader, AssistantsPageName, Described(AssistantsPageTitle, "droplet"), replaces: null);

        Assert.False(answer.TryGetProperty("alreadyPublished", out _));
        Assert.Equal<(string, string?)[]>([("nameOrTitleHeldByAPage", AssistantsPageName)], Found(answer));
    }

    [Fact]
    public async Task One_read_of_the_pages_answers_a_check_with_replaces_and_no_Thing_of_a_kind_is_asked_for()
    {
        using var reader = new PageReader();
        var reads = Reads();

        await reader.CheckDescriptionAsync(null, Described(AssistantsPageTitle, AssistantsPageIcon), AssistantsPageName, English, reads, s_none);

        var selector = JsonDocument.Parse(Assert.Single(reads.Selectors)).RootElement;
        Assert.Equal([HandBuiltModel.PageRoleId], selector.GetProperty("boundTypes").EnumerateArray().Select(role => role.GetString()));
        Assert.False(selector.TryGetProperty("types", out _));
        Assert.Empty(reads.Got);
    }

    private static string Described(string title, string icon = "droplet") => JsonSerializer.Serialize(new
    {
        title,
        icon,
        sections = new object[] { new { title = "Watch", widgets = Array.Empty<object>() } },
    });

    private static JsonObject AssistantsPage(string id, string name, string title, string icon)
    {
        var description = JsonNode.Parse(Described(title, icon))!.AsObject();
        description["designed"] = true;
        return new JsonObject
        {
            ["Id"] = id,
            ["Name"] = name,
            ["IsArchetype"] = false,
            ["Properties"] = new JsonObject
            {
                ["specification"] = new JsonObject { ["typeInfo"] = "vos.String", ["value"] = description.ToJsonString() },
            },
            ["DerivedProperties"] = null,
            ["InheritedOverrides"] = null,
            ["States"] = new JsonArray(),
            ["Relationships"] = new JsonArray(),
        };
    }

    private static SelectedThings WithAPublishedPage(params JsonObject[] furtherPages)
    {
        var selected = HandBuiltModel.Selected();
        var things = JsonNode.Parse(selected.ThingsJson)!.AsArray();
        var relationships = JsonNode.Parse(selected.RelationshipsJson)!.AsArray();
        JsonObject[] pages = [AssistantsPage(AssistantsPageId, AssistantsPageName, AssistantsPageTitle, AssistantsPageIcon), .. furtherPages];
        foreach (var page in pages)
        {
            things.Add(page);
            relationships.Add(new JsonObject
            {
                ["Id"] = $"00000000-0000-4000-9000-{relationships.Count:D12}",
                ["Name"] = null,
                ["SubjectId"] = (string)page["Id"]!,
                ["PredicateId"] = IsId,
                ["TargetId"] = PageKindId,
                ["Properties"] = new JsonObject(),
                ["InheritedOverrides"] = null,
                ["States"] = new JsonArray(),
            });
        }
        return new SelectedThings(things.ToJsonString(), relationships.ToJsonString());
    }

    private static ReadsAnsweredFromMemory Reads(SelectedThings? model = null) => new(model ?? WithAPublishedPage());

    private static async Task<JsonElement> CheckedAsync(PageReader reader, string? name, string description, string? replaces, SelectedThings? model = null) =>
        JsonDocument.Parse(await reader.CheckDescriptionAsync(name, description, replaces, English, Reads(model), s_none)).RootElement;

    private static (string Code, string? Named)[] Found(JsonElement answer) =>
        [.. answer.GetProperty("refusals").EnumerateArray().Select(finding => (
            finding.GetProperty("code").GetString()!,
            finding.TryGetProperty("named", out var named) ? named.GetString() : null))];
}
