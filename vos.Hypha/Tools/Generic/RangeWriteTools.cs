using System.ComponentModel;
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
public sealed class RangeWriteTools(ModelClients clients, ILogger<ActivityReport> reportLogger)
{
    private const string NotTriedOnARelationship =
        "A condition on a relationship cannot be tried, so it is not known here whether its state would change.";

    private const string WhichThing = "The Thing or the kind, by its identifier or its name. Name this or a relationship.";
    private const string WhichRelationship = "The relationship, by its identifier, as list_relationships gives it.";

    private const string WhatTheTrialShows =
        "On a Thing or a kind the change is tried first: wouldEnter and wouldLeave name the Things whose state would change, tried "
        + "says how many were tried, and ofThings how many Things there are. mayStart names the connections that watch the state, "
        + "each with the service it calls; a call cannot be taken back. On a relationship the change is not tried. "
        + "Where boundsThatGo is given, the earlier condition also held bounds, and those cannot be stated again with these tools. "
        + "A range that a Thing of its own declares is refused, and the refusal names that Thing. ";

    [McpServerTool(Name = "set_range", Title = "State a range", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "States the condition of a range: while it holds, the Thing is in the state of that name. It adds the range, or replaces "
        + "the condition it has. On a kind it reaches every Thing of the kind that has no condition of its own for it. "
        + AgreedChange.HowAChangeIsAgreed + WhatTheTrialShows
        + "The answer gives the earlier condition under change.from. To put the change back: where change.held is own, state that "
        + "condition again; where it is inheritedOnly or notHeld, use delete_range.")]
    [RequiresPolicy(MyceliumPolicy.ManageRanges)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("GET /api/things/{id:guid}/ranges")]
    [ReachesRoute("GET /api/relationships/{id:guid}")]
    [ReachesRoute("GET /api/relationships/{id:guid}/ranges")]
    [ReachesRoute("POST /api/ranges/validate")]
    [ReachesRoute("POST /api/things/{id:guid}/criteria/verdicts")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("POST /api/things/{id:guid}/ranges")]
    [ReachesRoute("POST /api/relationships/{id:guid}/ranges")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> SetRangeAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The name of the range, which is also the name of the state.")] string range,
        [Description("The condition, such as quantity < capacityM3 * 0.25.")] string condition,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(WhichThing)] string? thing = null,
        [Description(WhichRelationship)] string? relationship = null,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(range)) throw new McpException("Give a name that is not empty.");
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var judged = await JudgedAsync(change, thing, relationship);
        var declarations = await DeclarationsAsync(change, judged, range);
        await RefuseAConditionThatCannotBeReadAsync(change.Mycelium, condition);

        var own = ConditionHeld.Own(judged.Ranges, range);
        var held = own ?? ConditionHeld.Inherited(judged.Ranges, range);
        if (own?.Criteria == condition)
            throw new McpException($"{QuotedText.Of(range)} already has this condition here, so there is nothing to change.");

        var shown = Shown("state a range", judged, range);
        shown["held"] = held is null ? "notHeld" : held.IsOwn ? "own" : "inheritedOnly";
        if (held?.InheritedFrom is { } kind) shown["inheritedFrom"] = kind;
        shown["from"] = held?.Criteria;
        shown["to"] = condition;
        await ShowWhatItReachesAsync(change, shown, judged, range, held?.Criteria, condition, own, declarations);

        return await change.WriteAsync(
            shown, $"state the range {QuotedText.Of(range)} on {judged.Described} as {QuotedText.Of(condition)}",
            () => judged.Relationship is null
                ? change.Mycelium.CreateRangeAsync(judged.Id, range, condition)
                : change.Mycelium.CreateRelationshipRangeAsync(judged.Id, range, condition));
    }

    [McpServerTool(Name = "delete_range", Title = "Remove a range", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "Removes the condition a Thing, a kind or a relationship itself has for a range. Where a kind it is of has one too, that one "
        + "applies again, and the preview gives it under to. "
        + AgreedChange.HowAChangeIsAgreed + WhatTheTrialShows
        + "The answer gives the condition removed under change.from, and set_range states it again.")]
    [RequiresPolicy(MyceliumPolicy.ManageRanges)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("GET /api/things/{id:guid}/ranges")]
    [ReachesRoute("GET /api/relationships/{id:guid}")]
    [ReachesRoute("GET /api/relationships/{id:guid}/ranges")]
    [ReachesRoute("POST /api/things/{id:guid}/criteria/verdicts")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("DELETE /api/things/{id:guid}/ranges/{name}")]
    [ReachesRoute("DELETE /api/relationships/{id:guid}/ranges/{name}")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> DeleteRangeAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The name of the range.")] string range,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(WhichThing)] string? thing = null,
        [Description(WhichRelationship)] string? relationship = null,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var judged = await JudgedAsync(change, thing, relationship);
        var declarations = await DeclarationsAsync(change, judged, range);
        if (ConditionHeld.Own(judged.Ranges, range) is not { } own)
            throw new McpException(ConditionHeld.Inherited(judged.Ranges, range) is { InheritedFrom: { } kind }
                ? $"{QuotedText.Of(range)} is inherited from the kind {QuotedText.Of(kind)}, so there is nothing of its own to remove here."
                : $"There is no range named {QuotedText.Of(range)} here.");

        var inherited = ConditionHeld.Inherited(judged.Ranges, range);
        var shown = Shown("remove a range", judged, range);
        shown["from"] = own.Criteria;
        shown["to"] = inherited?.Criteria;
        if (inherited is not null) shown["inheritedFrom"] = inherited.InheritedFrom;
        await ShowWhatItReachesAsync(change, shown, judged, range, own.Criteria, inherited?.Criteria, own, declarations);

        return await change.WriteAsync(
            shown, $"remove the range {QuotedText.Of(range)} from {judged.Described}",
            () => AgreedChange.UnlessGoneAsync(judged.Relationship is null
                ? change.Mycelium.DeleteRangeAsync(judged.Id, range)
                : change.Mycelium.DeleteRelationshipRangeAsync(judged.Id, range)));
    }

    private sealed record Judged(Guid Id, string Name, bool IsKind, RelationshipWriteTools.Found? Relationship, JsonElement Ranges)
    {
        public string Described => Relationship is null ? $"Thing {Id}" : $"relationship {Id}";
    }

    private static async Task<Judged> JudgedAsync(AgreedChange change, string? thing, string? relationship)
    {
        if ((thing is null) == (relationship is null)) throw new McpException(ThingTools.ThingOrRelationship);

        if (relationship is not null)
        {
            var along = await RelationshipWriteTools.FindAsync(change, relationship);
            await RelationshipWriteTools.RefuseARecordOfThePlatformAsync(change.Mycelium, along.PredicateId);
            return new Judged(along.Id, along.Predicate, false, along, await change.Mycelium.GetRelationshipRangesAsync(along.Id));
        }

        var found = await change.FindAsync(thing!);
        var isKind = await change.Mycelium.GetThingAsync(found.Id) is { } held && held.IsTrue("IsArchetype");
        return new Judged(found.Id, found.Name, isKind, null, await change.Mycelium.GetRangesAsync(found.Id));
    }

    private static async Task<RangeDeclarations?> DeclarationsAsync(AgreedChange change, Judged judged, string range)
    {
        if (judged.Relationship is not null) return null;

        var declarations = await RangeDeclarations.OfAsync(change.Mycelium, judged.Id, range);
        return declarations.DeclaredBy is not { } declaring
            ? declarations
            : throw new McpException(
                $"{QuotedText.Of(range)} on {QuotedText.Of(judged.Name)} is declared by a Thing of its own, {QuotedText.Of(declaring.Name)} "
                + $"({declaring.Id}). Its condition is that Thing's Criteria, which set_input changes.");
    }

    private static async Task RefuseAConditionThatCannotBeReadAsync(MyceliumClient mycelium, string condition)
    {
        var checkedWording = await mycelium.ValidateCriteriaAsync(condition);
        if (!checkedWording.GetProperty("isValid").GetBoolean())
            throw new McpException($"The platform cannot read the condition: {QuotedText.Of(checkedWording.GetProperty("error").GetString() ?? "")}");
    }

    private static JsonObject Shown(string write, Judged judged, string range)
    {
        var shown = new JsonObject { ["write"] = write, ["range"] = range };
        if (judged.Relationship is { } along)
            shown["relationship"] = new JsonObject
            {
                ["id"] = along.Id.ToString(), ["subject"] = AgreedChange.Shown(along.Subject), ["predicate"] = along.Predicate,
                ["target"] = AgreedChange.Shown(along.Target),
            };
        else
            shown[judged.IsKind ? "kind" : "thing"] = AgreedChange.Shown(new NamedThing(judged.Id, judged.Name));
        return shown;
    }

    private static async Task ShowWhatItReachesAsync(
        AgreedChange change, JsonObject shown, Judged judged, string range, string? from, string? to, ConditionHeld? own,
        RangeDeclarations? declarations)
    {
        if (own is { Bounds.Count: > 0 }) shown["boundsThatGo"] = new JsonArray([.. own.Bounds.Select(bound => (JsonNode)bound)]);
        if (declarations is null)
        {
            shown["notTried"] = NotTriedOnARelationship;
            return;
        }

        var trial = await RangeTrial.OfAsync(change.Mycelium, new TriedThing(judged.Id, judged.Name), judged.IsKind, range, from, to);
        JsonArray Names(IReadOnlyList<TriedThing> things) =>
            [.. things.Select(each => (JsonNode)(change.Personal.Holds(each.Id) ? PersonalDetails.Withheld : each.Name))];
        shown["ofThings"] = trial.OfThings;
        shown["tried"] = trial.Tried;
        shown["wouldEnter"] = Names(trial.WouldEnter);
        shown["wouldLeave"] = Names(trial.WouldLeave);
        if (to is not null && declarations.MayStart.Count > 0)
            shown["mayStart"] = new JsonArray([.. declarations.MayStart.Select(watching => (JsonNode)watching.Shown())]);
    }
}
