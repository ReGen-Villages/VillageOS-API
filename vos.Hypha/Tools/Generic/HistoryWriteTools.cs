using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.Hypha.Tools.Pages;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Generic;

[McpServerToolType]
public sealed class HistoryWriteTools(ModelClients clients, ILogger<ActivityReport> reportLogger)
{
    [McpServerTool(Name = "set_history_kept", Title = "State how much history is kept", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "States how much of its history one property of a Thing, a kind or a relationship keeps. It changes only a property that "
        + "holder has itself. What is not kept cannot be recovered, and stating the earlier setting again does not bring it back. "
        + AgreedChange.HowAChangeIsAgreed
        + "The preview gives the setting now, the new one, and what is lost under it in lost: tell the person.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("GET /api/things/{id:guid}/properties/by-path/{*path}")]
    [ReachesRoute("GET /api/things/{id:guid}/properties/{name}/mode")]
    [ReachesRoute("GET /api/relationships/{id:guid}")]
    [ReachesRoute("GET /api/relationships/{id:guid}/properties/by-path/{*path}")]
    [ReachesRoute("GET /api/relationships/{id:guid}/properties/{name}/mode")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("PUT /api/things/{id:guid}/properties/{name}/mode")]
    [ReachesRoute("PUT /api/relationships/{id:guid}/properties/{name}/mode")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> SetHistoryKeptAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The name of the property.")] string property,
        [Description(
            "FullHistory keeps every value. RingBuffer keeps every value on disk and the newest ones, as many as number says, in "
            + "memory. SampledByObservations keeps one reading of as many as number says. SampledByTime keeps the newest reading in "
            + "each period of as many seconds as number says. CurrentOnly keeps the current value alone.")] string mode,
        [Description(InputWriteTools.Why)] string? reason,
        [Description("The number that RingBuffer, SampledByObservations and SampledByTime need. Leave it out for the other two.")] int? number = null,
        [Description("The Thing or the kind, by its identifier or its name. Name this or a relationship.")] string? thing = null,
        [Description("The relationship, by its identifier, as list_relationships gives it.")] string? relationship = null,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        if ((thing is null) == (relationship is null)) throw new McpException(ThingTools.ThingOrRelationship);

        RelationshipWriteTools.RefuseWhatThePlatformWrites(property);
        var to = HistoryKept.Stated(mode, number);
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var (holder, described) = thing is not null
            ? await OnAThingAsync(change, thing)
            : await OnARelationshipAsync(change, relationship!);

        var held = await AgreedChange.HeldAsync(property, () => thing is not null
            ? change.Mycelium.GetThingPropertyByPathAsync(holder, property)
            : change.Mycelium.GetRelationshipPropertyByPathAsync(holder, property));
        if (held is null) throw new McpException($"There is no property {QuotedText.Of(property)} here.");
        if (held.IsInherited)
            throw new McpException(
                $"{QuotedText.Of(property)} is inherited here{(held.InheritedFrom is { } source ? $" from Thing {source}" : "")}, "
                + "so how much history it keeps is stated where it is declared.");

        var from = HistoryKept.From(thing is not null
            ? await change.Mycelium.GetPropertyModeAsync(holder, property)
            : await change.Mycelium.GetRelationshipPropertyModeAsync(holder, property));
        if (from == to) throw new McpException($"{QuotedText.Of(property)} keeps its history so already, so there is nothing to change.");

        var shown = new JsonObject
        {
            ["write"] = "state how much history is kept", [thing is not null ? "thing" : "relationship"] = described, ["property"] = property,
            ["from"] = Shown(from), ["to"] = Shown(to), ["lost"] = to.Lost,
        };
        return await change.WriteAsync(
            shown, $"keep the history of {QuotedText.Of(property)} on {(thing is not null ? "Thing" : "relationship")} {holder} as {to.Mode} {to.Number}".TrimEnd(),
            () => thing is not null
                ? change.Mycelium.SetPropertyModeAsync(holder, property, to.Mode, to.RingBufferSize, to.SampleRate, to.SampleSeconds)
                : change.Mycelium.SetRelationshipPropertyModeAsync(holder, property, to.Mode, to.RingBufferSize, to.SampleRate, to.SampleSeconds));
    }

    private static async Task<(Guid Holder, JsonObject Described)> OnAThingAsync(AgreedChange change, string thing)
    {
        var found = await change.FindAsync(thing);
        return (found.Id, AgreedChange.Shown(found));
    }

    private static async Task<(Guid Holder, JsonObject Described)> OnARelationshipAsync(AgreedChange change, string relationship)
    {
        var along = await RelationshipWriteTools.FindAsync(change, relationship);
        await RelationshipWriteTools.RefuseARecordOfThePlatformAsync(change.Mycelium, along.PredicateId);
        return (along.Id, RelationshipWriteTools.Shown(along));
    }

    private static JsonObject Shown(HistoryKept kept) => new() { ["mode"] = kept.Mode, ["number"] = kept.Number };
}
