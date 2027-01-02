using System.ComponentModel;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.Hypha.Tools.Pages;
using vos.Hypha.Tools.Process;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Generic;

[McpServerToolType]
public sealed class GroupWriteTools(ModelClients clients, ILogger<ActivityReport> reportLogger)
{
    [McpServerTool(Name = "delete_group", Title = "Remove a Thing and all it holds", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "Removes one Thing together with every Thing reached from it along the predicates you name, such as contains. It cannot be "
        + "undone: no tool brings the Things back. The platform refuses a group that reaches a kind, a service or a Thing shared "
        + "between groups. "
        + AgreedChange.HowAChangeIsAgreed
        + "The preview gives each kind with its count, the predicates followed, and the names of the Things up to the usual limit; "
        + "a Thing of two kinds is counted under both, and personal details are counted and not named. Exactly the group shown is "
        + "removed, or nothing. To remove one Thing alone, use delete_thing.")]
    [RequiresPolicy(MyceliumPolicy.EditorOrAdmin)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("POST /api/model/prune")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> DeleteGroupAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The Thing the group starts from, by its identifier or its name.")] string thing,
        [Description("The names of the predicates to follow from it, such as contains. Ask the person which; do not choose them yourself.")] IReadOnlyList<string> predicates,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        if (predicates.Count == 0) throw new McpException("Name at least one predicate to follow. To remove one Thing alone, use delete_thing.");

        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var found = await change.FindAsync(thing);
        var group = (await change.Mycelium.ShowGroupAsync(found.Id, predicates)).EnumerateArray()
            .Select(each => new NamedThing(each.GetProperty("id").GetGuid(), each.GetProperty("name").GetString() ?? "")).ToList();
        var nameable = group.Where(each => !change.Personal.Holds(each.Id)).ToList();
        var kindsOf = await ThingRelationships.KindsOfAsync(change.Mycelium, group.Select(each => each.Id).ToHashSet());

        var shown = new JsonObject
        {
            ["write"] = "remove a group", ["thing"] = AgreedChange.Shown(found),
            ["predicatesFollowed"] = new JsonArray([.. predicates.Select(each => (JsonNode)each)]),
            ["count"] = group.Count,
            ["kinds"] = await CountedByKindAsync(change, kindsOf),
            ["withoutAKind"] = group.Count(each => !kindsOf.Contains(each.Id)),
            ["things"] = new JsonArray([.. nameable.Take(ListingLimits.Default).Select(each => (JsonNode)each.Name)]),
            ["notNamed"] = Math.Max(0, nameable.Count - ListingLimits.Default),
            ["personalDetails"] = group.Count - nameable.Count,
            ["cannotBeUndone"] = true,
        };
        return await change.WriteAsync(
            shown, $"remove the group of {group.Count} Things that starts from Thing {found.Id}",
            () => RemoveExactlyAsync(change.Mycelium, found.Id, predicates, [.. group.Select(each => each.Id)]),
            restsOn: string.Join(',', group.Select(each => each.Id).Order()));
    }

    private static async Task<JsonArray> CountedByKindAsync(AgreedChange change, ILookup<Guid, Guid> kindsOf)
    {
        var counted = kindsOf.SelectMany(kinds => kinds.Distinct()).CountBy(kind => kind).ToList();
        var names = await ThingRelationships.NamesOfAsync(change.Mycelium, [.. counted.Select(each => each.Key)]);
        return
        [
            .. counted
                .Select(each => (
                    Kind: change.Personal.Holds(each.Key) ? PersonalDetails.Withheld : names.GetValueOrDefault(each.Key, each.Key.ToString()),
                    Count: each.Value))
                .OrderByDescending(each => each.Count).ThenBy(each => each.Kind, StringComparer.Ordinal)
                .Select(each => (JsonNode)new JsonObject { ["kind"] = each.Kind, ["count"] = each.Count }),
        ];
    }

    private static async Task RemoveExactlyAsync(MyceliumClient mycelium, Guid start, IReadOnlyList<string> predicates, IReadOnlyList<Guid> agreed)
    {
        try
        {
            await mycelium.PruneExactlyAsync(start, predicates, agreed);
        }
        catch (HttpRequestException refused) when (refused.StatusCode == HttpStatusCode.Conflict)
        {
            // The platform's own words name every Thing of the group, personal details included.
            throw new HttpRequestException("The group is no longer the one that was shown. Ask for the preview again.");
        }
    }
}
