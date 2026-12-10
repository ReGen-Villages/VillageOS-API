using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.Pages;
using vos.PlatformClient;
using vos.StableIdentifiers;

namespace vos.Hypha.Tools.Pages;

[McpServerToolType]
public sealed class PublishTools(ModelClients clients, PageReader reader, ILogger<ActivityReport> reportLogger)
{
    private const string DefaultLanguage = "en";
    private const string DescriptionProperty = "specification";
    private const string DescriptionType = "vos.String";

    [McpServerTool(Name = "publish_page", Title = "Publish a page", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "Publishes a page in a model: a new page under a name no page holds, or with replaces a new description for a page an "
        + "assistant or the designer published. The description is checked as the console's designer checks it, against the widget "
        + "types and binding kinds a page knows and against the kinds, properties, predicates and states the model holds; a "
        + "description that is refused is answered with each refusal as a sentence and nothing is written. A warning does not stop "
        + "a publish and is answered with it. With preview true, the default, it answers the findings and a digest and writes "
        + "nothing. With preview false it writes only once the person has agreed: where the chat application cannot ask the "
        + "person, show them the preview and call again with confirm_digest set to the digest. A page the seed published is not "
        + "replaced; publish under a new name. No tool removes a page. "
        + "The check reads the model's kinds, not the values Things hold, so it cannot see a ranking that orders text, a column "
        + "holding a very long text, or a map whose grid is too large to draw. After publishing, read the page with read_page and "
        + "tell the person if a ranking orders text or a column is very wide. "
        + "Known limit: publishing under the name of a page that was removed makes the new page with the removed page's "
        + "identifier, and a read of a past instant then no longer shows the removed page; say so before publishing under a name "
        + "the person says was used before.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [RequiresBoundRole(PageRoles.Page)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute(PageReadRoutes.ThingsInAStateRoute)]
    [ReachesRoute(PageReadRoutes.RangesOfAThingRoute)]
    [ReachesRoute(PageReadRoutes.AggregateRoute)]
    [ReachesRoute(PageReadRoutes.ReduceRoute)]
    [ReachesRoute(PageReadRoutes.ServiceEndpointRoute)]
    [ReachesRoute("POST /api/model/fragment")]
    [ReachesRoute("PUT /api/things/{id:guid}/properties")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("POST /api/operator-activity")]
    public Task<JsonElement> PublishPageAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The page description as a JSON object: a title, an icon and sections of widgets.")] JsonElement description,
        [Description("Why the page is published, in the person's words; kept with the record of the write. At most 500 characters.")] string? reason,
        [Description("The page's name. A new page needs one, and it also gives the page its identifier. Left out with replaces, where the page keeps its name.")] string? name = null,
        [Description("Left out for a new page. To change a page: that page, by its identifier or its name, as list_pages gives them.")] string? replaces = null,
        [Description("True to answer the findings and a digest without writing; false to write once agreed.")] bool preview = true,
        [Description("The digest a preview answered with, where the person was shown the preview and agreed to it.")] string? confirm_digest = null,
        [Description("The language the findings' sentences are worded in, as a language tag such as en or de. English where none is given.")] string? language = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default) =>
        PageTools.InWordsAsync(async () =>
        {
            var because = PressTools.ReasonGiven(reason, "A publish");
            var mycelium = await clients.ForAsync(model);
            var reads = new MyceliumPageReads(mycelium);
            var check = JsonNode.Parse(await reader.CheckDescriptionAsync(
                name, description.GetRawText(), replaces, language ?? DefaultLanguage, reads, cancellation))!.AsObject();

            if (check["alreadyPublished"] is JsonObject published)
                return PageTools.Answered(new JsonObject { ["written"] = false, ["alreadyPublished"] = true, ["page"] = published.DeepClone() }, reads);

            var publishedAs = (string)check["name"]!;
            var replaced = check["replaces"] as JsonObject;
            var publishes = replaced is null
                ? $"This makes a new page, named {QuotedText.Of(publishedAs)}"
                : $"This replaces the description of the page {QuotedText.Of(publishedAs)}";
            JsonObject Unwritten() => new()
            {
                ["written"] = false,
                ["publishes"] = publishes,
                ["name"] = publishedAs,
                ["refusals"] = check["refusals"]!.DeepClone(),
                ["warnings"] = check["warnings"]!.DeepClone(),
            };
            if (check["refusals"]!.AsArray().Count > 0) return PageTools.Answered(Unwritten(), reads);

            var composed = (string)check["description"]!;
            var shown = string.Join('\n', new[] { $"{publishes}." }
                .Concat(check["warnings"]!.AsArray().Select(warning => (string)warning!["sentence"]!)));
            var restsOn = composed + (string?)replaced?["id"];
            if (preview)
            {
                var previewed = Unwritten();
                previewed["digest"] = Confirmation.DigestOf(shown, restsOn);
                return PageTools.Answered(previewed, reads);
            }

            var confirmed = await Confirmation.AskAsync(call, shown, destroys: true, confirm_digest, cancellation, restsOn);
            if (!confirmed.MayWrite)
            {
                var notWritten = Unwritten();
                notWritten["digest"] = confirmed.Digest;
                notWritten["refusal"] = confirmed.Refusal;
                return PageTools.Answered(notWritten, reads);
            }

            Guid pageId;
            Func<Task> write;
            if (replaced is null)
            {
                if (check["pageKind"] is null || check["isPredicate"] is null)
                    throw new McpException("The model binds no kind to the page role or names no \"is\", so there is nothing to make the page one of.");
                pageId = StableIdentifier.DeriveVersion5(Guid.Parse((string)check["pageKind"]!), publishedAs);
                var fragment = NewPage(pageId, publishedAs, composed, (string)check["isPredicate"]!, (string)check["pageKind"]!);
                write = () => mycelium.ApplyFragmentAsync(fragment);
            }
            else
            {
                pageId = Guid.Parse((string)replaced["id"]!);
                write = () => mycelium.SetPropertyAsync(pageId, DescriptionProperty, DescriptionType, composed);
            }

            var described = replaced is null
                ? $"publish the page {QuotedText.Of(publishedAs)} as Thing {pageId}"
                : $"replace the description of the page {QuotedText.Of(publishedAs)}, Thing {pageId}";
            var report = new ActivityReport(mycelium, reportLogger);
            string Reported() => $"{described}, through an assistant, because: {QuotedText.Of(because)}";
            try
            {
                await write();
            }
            catch (Exception refused) when (refused is HttpRequestException or KeyRefusedException)
            {
                await report.ReportAsync(Reported(), succeeded: false);
                throw new McpException($"The platform refused the write, and nothing was written: {refused.Message}");
            }

            var reported = await report.ReportAsync(Reported());
            return PageTools.Answered(
                new JsonObject
                {
                    ["written"] = true,
                    ["page"] = new JsonObject { ["id"] = pageId.ToString(), ["name"] = publishedAs },
                    ["warnings"] = check["warnings"]!.DeepClone(),
                    ["reported"] = reported,
                },
                reads);
        });

    // One fragment, so a refused write leaves no Thing without a kind behind.
    private static string NewPage(Guid pageId, string name, string description, string isPredicate, string pageKind) =>
        new JsonObject
        {
            ["Name"] = name,
            ["Things"] = new JsonArray(new JsonObject
            {
                ["Id"] = pageId.ToString(),
                ["Name"] = name,
                ["Properties"] = new JsonObject
                {
                    [DescriptionProperty] = new JsonObject { ["typeInfo"] = DescriptionType, ["value"] = description },
                },
            }),
            ["Relationships"] = new JsonArray(new JsonObject { ["Subject"] = pageId.ToString(), ["Predicate"] = isPredicate, ["Target"] = pageKind }),
        }.ToJsonString();
}
