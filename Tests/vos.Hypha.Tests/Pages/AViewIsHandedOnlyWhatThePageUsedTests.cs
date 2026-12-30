using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using Xunit;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Pages;

public class AViewIsHandedOnlyWhatThePageUsedTests
{
    private const string SiteKind = "00000000-0000-4000-8000-000000000501";
    private const string SpringKind = "00000000-0000-4000-8000-000000000502";
    private const string Has = "00000000-0000-4000-8000-000000000503";
    private const string NotSelected = "00000000-0000-4000-8000-000000000504";
    private const string Settings = "00000000-0000-4000-8000-000000000505";

    private static readonly string s_sitePage = new JsonObject
    {
        ["title"] = "Site",
        ["compare"] = new JsonObject { ["label"] = "site", ["archetype"] = SiteKind },
        ["sections"] = new JsonArray(new JsonObject
        {
            ["widgets"] = new JsonArray(
                Figure("Rainfall", new JsonObject { ["kind"] = "property", ["thing"] = "$scope", ["property"] = "rainfallMillimetres" }),
                Figure("Springs", new JsonObject
                {
                    ["kind"] = "aggregate", ["archetype"] = SpringKind, ["reduction"] = "count", ["scope"] = new JsonObject { ["viaPredicate"] = Has },
                })),
        }),
    }.ToJsonString();

    private static JsonObject Figure(string title, JsonObject value) => new() { ["type"] = "kpi", ["title"] = title, ["value"] = value };

    private static string Site(int number) => $"00000000-0000-4000-8000-0000000006{number:D2}";

    private static string SpringOf(int number) => $"00000000-0000-4000-8000-0000000007{number:D2}";

    private static JsonObject PropertiesNoPageNames(int count) =>
        new(Enumerable.Range(1, count).Select(number => KeyValuePair.Create<string, JsonNode?>(
            $"soilDepthAtPoint{number}Metres", new JsonObject { ["typeInfo"] = "vos.Double", ["value"] = 1.5 })));

    private static string ModelWithSites(int count, int moreProperties = 0)
    {
        var sites = Enumerable.Range(1, count).ToList();
        return HandMadePages.SelectionWith(
            [
                HandMadePages.Thing(SiteKind, "Site", isKind: true, PropertiesNoPageNames(moreProperties)), HandMadePages.Thing(SpringKind, "Spring", isKind: true), HandMadePages.Thing(Has, "has"),
                .. sites.Select(number => HandMadePages.Thing(Site(number), $"Site {number}", properties: new JsonObject
                {
                    ["rainfallMillimetres"] = new JsonObject { ["typeInfo"] = "vos.Double", ["value"] = 600.5 },
                })),
                .. sites.Select(number => HandMadePages.Thing(SpringOf(number), $"Spring {number}", properties: PropertiesNoPageNames(moreProperties))),
            ],
            [
                (Has, HandMadePages.IsId, HandMadePages.PredicateKind),
                .. sites.SelectMany(number => new[]
                {
                    (Site(number), HandMadePages.IsId, SiteKind), (SpringOf(number), HandMadePages.IsId, SpringKind),
                    (Site(number), Has, SpringOf(number)), (Site(number), Has, NotSelected),
                }),
            ],
            (HandMadePages.FirstPageId, "Site page", s_sitePage), (HandMadePages.SecondPageId, "Springs page", """{"title":"Springs","sections":[]}"""));
    }

    private static Task<ServerUnderTest> ServingSitesAsync(
        int count, ConcurrentQueue<string>? selectors = null, int? mostBytes = null, int moreProperties = 0)
    {
        var model = ModelWithSites(count, moreProperties);
        return StartAsync(
            MyceliumFor(() => "viewer", request =>
            {
                var path = request.RequestUri!.PathAndQuery;
                if (path == "/api/snapshots")
                {
                    selectors?.Enqueue(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                    return Json($$"""{"watermark":1,"snapshot":{{model}}}""");
                }
                if (mostBytes is not null && path == $"/api/things?boundBy={AssistantSettings.Role}")
                    return Json($$"""{"Id":"{{Settings}}","Name":"Assistant settings"}""");
                return mostBytes is not null && path == $"/api/things/{Settings}/properties/by-path/mostBytesHandedToAView"
                    ? Json($$"""{"Path":"mostBytesHandedToAView","Value":{{mostBytes}},"Type":"vos.Integer","IsInherited":true}""")
                    : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
            }),
            APageIsHandedToAViewTests.DrawingViews());
    }

    private static async Task<CallToolResult> ReadForAsync(ServerUnderTest server, params string[] scopes)
    {
        var asked = new Dictionary<string, object?> { ["page"] = HandMadePages.FirstPageId };
        if (scopes.Length > 0) asked["scopes"] = scopes;
        var answer = await server.Client.CallToolAsync("read_page", asked);
        answer.IsError.Should().NotBe(true, TextOf(answer));
        return answer;
    }

    private static async Task<JsonElement> HandedForAsync(ServerUnderTest server, params string[] scopes)
    {
        var answer = await ReadForAsync(server, scopes);
        answer.StructuredContent.Should().NotBeNull(TextOf(answer));
        return JsonSerializer.SerializeToElement(answer.StructuredContent);
    }

    private static List<string> ThingsIn(JsonElement handed) =>
        handed.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("Id").GetString()!).ToList();

    [FactWhereTheViewIsBuilt]
    public async Task Neither_the_other_sites_nor_the_other_pages_are_handed_over_with_the_site_asked_for()
    {
        await using var server = await ServingSitesAsync(4);

        var things = ThingsIn(await HandedForAsync(server, Site(1)));

        things.Should().Contain([HandMadePages.FirstPageId, Site(1), SpringOf(1), SiteKind, SpringKind, Has, HandMadePages.IsId, HandMadePages.BindsId]);
        things.Should().NotContain([HandMadePages.SecondPageId, Site(2), Site(3), Site(4), SpringOf(2), SpringOf(3), SpringOf(4)]);
    }

    [FactWhereTheViewIsBuilt]
    public async Task Each_relationship_handed_over_runs_along_a_predicate_and_between_two_Things_handed_over()
    {
        await using var server = await ServingSitesAsync(4);

        var handed = await HandedForAsync(server, Site(1));

        var named = handed.GetProperty("relationships").EnumerateArray()
            .SelectMany(relationship => new[] { "SubjectId", "PredicateId", "TargetId" }.Select(field => relationship.GetProperty(field).GetString()!))
            .ToList();
        named.Should().NotBeEmpty();
        named.Should().BeSubsetOf(ThingsIn(handed));
    }

    [FactWhereTheViewIsBuilt]
    public async Task What_is_handed_over_for_one_site_is_no_larger_in_a_model_of_four()
    {
        await using var one = await ServingSitesAsync(1);
        await using var four = await ServingSitesAsync(4);

        var amongOne = (await HandedForAsync(one, Site(1))).GetRawText().Length;
        var amongFour = (await HandedForAsync(four, Site(1))).GetRawText().Length;

        amongFour.Should().Be(amongOne);
    }

    [FactWhereTheViewIsBuilt]
    public async Task A_hundred_more_properties_that_the_page_does_not_look_up_make_what_is_handed_over_no_larger()
    {
        await using var few = await ServingSitesAsync(1);
        await using var many = await ServingSitesAsync(1, moreProperties: 100);

        var withFew = (await HandedForAsync(few, Site(1))).GetRawText();
        var withMany = (await HandedForAsync(many, Site(1))).GetRawText();

        withMany.Should().Be(withFew).And.Contain("rainfallMillimetres");
    }

    [FactWhereTheViewIsBuilt]
    public async Task Every_site_is_handed_over_where_none_is_named()
    {
        await using var server = await ServingSitesAsync(4);

        ThingsIn(await HandedForAsync(server)).Should().Contain([Site(1), Site(2), Site(3), Site(4)]);
    }

    [Fact]
    public async Task The_platform_is_not_asked_for_the_other_sites_when_the_page_is_read_for_one()
    {
        var selectors = new ConcurrentQueue<string>();
        await using var server = await ServingSitesAsync(4, selectors);

        await ReadForAsync(server, Site(1));

        var last = JsonDocument.Parse(selectors.Last()).RootElement;
        last.GetProperty("ids").EnumerateArray().Select(id => id.GetString()).Should().Contain(Site(1));
        last.GetProperty("typeIds").EnumerateArray().Select(id => id.GetString()).Should().NotContain(SiteKind);
    }

    [FactWhereTheViewIsBuilt]
    public async Task A_page_too_large_to_draw_says_to_name_one_Thing_only_where_none_was_named()
    {
        const string AskForOne = "Ask for one of the Things the page compares";
        await using var server = await ServingSitesAsync(4, mostBytes: 1);

        NotDrawn(await ReadForAsync(server)).Should().Contain("too large to draw").And.Contain(AskForOne);
        NotDrawn(await ReadForAsync(server, Site(1))).Should().Contain("too large to draw").And.NotContain(AskForOne);

        static string? NotDrawn(CallToolResult answer) => JsonDocument.Parse(TextOf(answer)).RootElement.GetProperty("notDrawn").GetString();
    }
}
