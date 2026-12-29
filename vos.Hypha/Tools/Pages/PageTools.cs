using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.Pages;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Pages;

[McpServerToolType]
public sealed class PageTools(ModelClients clients, PageReader reader, DeclaredInTheFirstRequest? earlier = null)
{
    private const string DefaultLanguage = "en";

    [McpServerTool(Name = "list_pages", Title = "List pages", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "Lists the pages the model publishes: each page's identifier, its name in the model and the title a person sees, "
        + "whether its description could be read, and the Things it compares, any of which read_page can be asked to read it for.")]
    [RequiresPolicy(MyceliumPolicy.ReadModel)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute(PageReadRoutes.ThingsInAStateRoute)]
    [ReachesRoute(PageReadRoutes.RangesOfAThingRoute)]
    [ReachesRoute(PageReadRoutes.AggregateRoute)]
    [ReachesRoute(PageReadRoutes.ReduceRoute)]
    [ReachesRoute(PageReadRoutes.ServiceEndpointRoute)]
    public Task<JsonElement> ListPagesAsync(
        [Description("The language names are ordered in, as a language tag such as en or de. English where none is given.")]
        string? language = null,
        [Description(ModelClients.ParameterDescription)]
        string? model = null,
        CancellationToken cancellation = default) =>
        InWordsAsync(async () =>
        {
            var reads = await MyceliumPageReads.WithholdingPersonalDetailsAsync(await clients.ForAsync(model));
            var asked = language ?? DefaultLanguage;
            var pages = new JsonArray();
            foreach (var page in await reader.ListPagesAsync(asked, reads, cancellation))
            {
                var scopes = page.Readable ? await reader.ScopesOfAsync(page.Id, asked, reads, cancellation) : [];
                pages.Add(new JsonObject
                {
                    ["id"] = page.Id,
                    ["name"] = page.Name,
                    ["title"] = page.Title,
                    ["readable"] = page.Readable,
                    ["compares"] = new JsonArray(scopes.Select(scope => (JsonNode)new JsonObject { ["id"] = scope.Id, ["name"] = scope.Name }).ToArray()),
                });
            }
            return Answered(new JsonObject { ["pages"] = pages }, reads);
        });

    [McpServerTool(Name = "read_page", Title = "Read a page", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "Reads one page the model publishes, in words. Each widget comes back in order: a figure with its value, its value as "
        + "the page writes it, its unit and where it came from; a verdict as the model's own sentences and the inputs it offers "
        + "to change; a worked figure with its formula and inputs. A chart comes back as its series, each with its name, its unit "
        + "and its figures, each figure with its value and its value as the page writes it. A table comes back as its rows. "
        + "The sentences are the model's own wording, which only a page holds. Where the page reads a property by a name that two "
        + "kinds of the Thing declare, the value is absent, and the widget's propertiesTwoKindsDeclare names each kind's full "
        + "path, which the page should write instead.")]
    [RequiresPolicy(MyceliumPolicy.ReadModel)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute(PageReadRoutes.ThingsInAStateRoute)]
    [ReachesRoute(PageReadRoutes.RangesOfAThingRoute)]
    [ReachesRoute(PageReadRoutes.AggregateRoute)]
    [ReachesRoute(PageReadRoutes.ReduceRoute)]
    [ReachesRoute(PageReadRoutes.ServiceEndpointRoute)]
    [ReachesRoute("GET /api/things/{id:guid}/properties/by-path/{*path}")]
#if VOS_PAGE_VIEW_IS_BUILT
    [McpMeta("ui", JsonValue = PageView.NamedInAToolsMetadata)]
#endif
    public Task<CallToolResult> ReadPageAsync(
        McpServer connected,
        [Description("The page, by its identifier, its name or its title, as list_pages gives them.")]
        string page,
        [Description(
            "The Things to read the page for, each by its identifier or its name, from those list_pages says the page compares. "
            + "Leave out to read the page across everything it compares.")]
        string[]? scopes = null,
        [Description("The language the page is worded in, as a language tag such as en or de. English where none is given.")]
        string? language = null,
        [Description(ModelClients.ParameterDescription)]
        string? model = null,
        CancellationToken cancellation = default) =>
        InWordsAsync(async () =>
        {
            var mycelium = await clients.ForAsync(model);
            var reads = await MyceliumPageReads.WithholdingPersonalDetailsAsync(mycelium);
            var asked = language ?? DefaultLanguage;
            var (pageId, scopeIds) = await PageAndScopesAsync(reader, page, scopes ?? [], asked, reads, cancellation);
            if (!PageView.IsDrawnBy(connected, earlier))
                return InText(Answered(Worded(await reader.ReadPageAsync(pageId, scopeIds, asked, reads, cancellation)), reads));

            var (readings, thingsUsed) = await reader.ReadPageToDrawAsync(pageId, scopeIds, asked, reads, cancellation);
            var answer = Worded(readings);
            var handed = JsonSerializer.SerializeToUtf8Bytes(
                await reads.HandedToAViewAsync(pageId, scopeIds, asked, thingsUsed), ServerProgram.AnswersAsDescribed);
            var most = await AssistantSettings.MostBytesHandedToAViewAsync(mycelium);
            if (handed.Length > most)
            {
                var couldNameOne = scopeIds is [null] && (await reader.ScopesOfAsync(pageId, asked, reads, cancellation)).Count > 1;
                answer["notDrawn"] = $"This page is too large to draw in the chat: it takes {handed.Length} bytes, and the model lets at most {most} be handed over."
                    + (couldNameOne ? " Ask for one of the Things the page compares, by its name, to have less handed over." : "");
                return InText(Answered(answer, reads));
            }

            var drawn = InText(Answered(answer, reads));
            drawn.StructuredContent = JsonElement.Parse(handed);
            return drawn;
        });

    private static JsonObject Worded(IReadOnlyList<string> readings) =>
        new() { ["readings"] = new JsonArray(readings.Select(reading => JsonNode.Parse(reading)).ToArray()) };

    private static CallToolResult InText(JsonElement answer) =>
        new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(answer, ServerProgram.AnswersAsDescribed) }] };

    [McpServerTool(Name = "explain", Title = "Explain a figure", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "Explains one figure of one Thing from the model alone, as data: its value, each range that judges it with the state "
        + "it names and whether the Thing holds that state, what it was worked out from, and its inputs with where each value "
        + "is held and which way the figure moves with it. It gives no sentence: the model's own wording for a figure is "
        + "written in a page, which read_page reads.")]
    [RequiresPolicy(MyceliumPolicy.ReadModel)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute(PageReadRoutes.ThingsInAStateRoute)]
    [ReachesRoute(PageReadRoutes.RangesOfAThingRoute)]
    [ReachesRoute(PageReadRoutes.AggregateRoute)]
    [ReachesRoute(PageReadRoutes.ReduceRoute)]
    [ReachesRoute(PageReadRoutes.ServiceEndpointRoute)]
    public Task<JsonElement> ExplainAsync(
        [Description("The Thing, by its identifier or its name.")]
        string thing,
        [Description("The name of the property to explain, as the model names it.")]
        string figure,
        [Description("The language numbers and input names are written in, as a language tag such as en or de. English where none is given.")]
        string? language = null,
        [Description(ModelClients.ParameterDescription)]
        string? model = null,
        CancellationToken cancellation = default) =>
        InWordsAsync(async () =>
        {
            var mycelium = await clients.ForAsync(model);
            var reads = await MyceliumPageReads.WithholdingPersonalDetailsAsync(mycelium);
            var explained = await reader.ExplainAsync(await reads.ThingAskedAsync(thing), figure, language ?? DefaultLanguage, reads, cancellation);
            return Answered(JsonNode.Parse(explained)!.AsObject(), reads);
        });

    internal static async Task<T> InWordsAsync<T>(Func<Task<T>> read)
    {
        try
        {
            return await read();
        }
        catch (PageNotReadException refused)
        {
            throw new McpException(refused.Message);
        }
    }

    internal static async Task<(string PageId, IReadOnlyList<string?> ScopeIds)> PageAndScopesAsync(
        PageReader reader, string page, IReadOnlyList<string> scopes, string language, MyceliumPageReads reads, CancellationToken cancellation,
        string? saidWhereNoPageIsFound = null)
    {
        var pages = await reader.ListPagesAsync(language, reads, cancellation);
        var isHeldAsAName = pages.Any(one => one.Name == page);
        var found = OneNamed(page, pages, one => one.Id, one => isHeldAsAName ? one.Name : one.Title, "page", saidWhereNoPageIsFound, heldAs: "the identifier, the name or the title");
        if (!found.Readable) throw new McpException($"The description of the page \"{found.Name}\" could not be read, so the page cannot be.");
        if (scopes.Count == 0) return (found.Id, [null]);

        var compared = await reader.ScopesOfAsync(found.Id, language, reads, cancellation);
        return (found.Id, scopes.Select(scope => (string?)OneNamed(scope, compared, one => one.Id, one => one.Name, "Thing the page compares").Id).ToList());
    }

    internal static T OneNamed<T>(
        string asked, IReadOnlyList<T> among, Func<T, string> idOf, Func<T, string> nameOf, string what, string? saidWhereNone = null,
        string heldAs = "the identifier or the name")
    {
        var byId = among.Where(one => string.Equals(idOf(one), asked, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byId.Count == 1) return byId[0];

        var byName = among.Where(one => nameOf(one) == asked).ToList();
        return byName.Count switch
        {
            1 => byName[0],
            0 => throw new McpException($"No {what} has {heldAs} \"{asked}\".{(saidWhereNone is null ? "" : " " + saidWhereNone)}"),
            _ => throw new McpException(
                $"More than one {what} is named \"{asked}\". Ask by identifier: {string.Join(", ", byName.Select(idOf))}."),
        };
    }

    internal static JsonElement Answered(JsonObject answer, MyceliumPageReads reads)
    {
        if (reads.Refused is { Count: > 0 } refused) answer["notAsked"] = new JsonArray(refused.Select(refusal => (JsonNode)refusal).ToArray());
        return JsonSerializer.SerializeToElement(answer);
    }
}
