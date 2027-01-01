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
public sealed class RelationshipWriteTools(ModelClients clients, ILogger<ActivityReport> reportLogger)
{
    // The version 5 identifier of the word stateRecord, so every model declares the same role Thing.
    public static readonly Guid StateRecordRole = new("100fdd31-d006-5024-b3d2-9a59dd8d2d64");

    private const string WhatThePlatformWritesAboutACall = "__Call";
    private const string WhichRelationship = "The relationship, by its identifier, as list_relationships gives it.";
    private const string WhichProperty = "The name of the property.";

    [McpServerTool(Name = "relate", Title = "Relate two Things", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description(
        "Relates one Thing to another along a predicate. Where the model already holds the relationship, the answer gives its "
        + "identifier under alreadyRelated and nothing is written. " + AgreedChange.HowAChangeIsAgreed
        + "Where the predicate calls a service, the preview names it under calls; a call cannot be taken back. "
        + "delete_relationship removes the relationship again.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("POST /api/model/fragment")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> RelateAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The Thing the relationship starts from, by its identifier or its name.")] string subject,
        [Description("The predicate, by its name or its identifier.")] string predicate,
        [Description("The Thing the relationship reaches, by its identifier or its name.")] string target,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var from = await change.FindAsync(subject);
        var along = await change.FindAsync(predicate);
        await RefuseARecordOfThePlatformAsync(change.Mycelium, along.Id);
        var to = await change.FindAsync(target);
        var held = await ThingRelationships.OfAsync(change.Mycelium, from.Id, along.Name, RelationshipDirection.Outgoing);
        if (held.Relationships.FirstOrDefault(each => each.PredicateId == along.Id && each.TargetId == to.Id) is { } already)
            return JsonSerializer.SerializeToElement(new JsonObject { ["written"] = false, ["alreadyRelated"] = already.Id.ToString() });

        var shown = Shown("relate", from, along.Name, to);
        if (await ServiceCalledByRelating.OfAsync(change.Mycelium, along.Id) is { } called) shown["calls"] = called.Shown();

        var id = Guid.NewGuid();
        var fragment = new JsonObject
        {
            ["Name"] = along.Name,
            ["Relationships"] = new JsonArray(new JsonObject
            {
                ["Id"] = id.ToString(), ["Subject"] = from.Id.ToString(), ["Predicate"] = along.Id.ToString(), ["Target"] = to.Id.ToString(),
            }),
        };
        return await change.WriteAsync(
            shown, $"relate Thing {from.Id} to Thing {to.Id} along {QuotedText.Of(along.Name)} as relationship {id}",
            () => change.Mycelium.ApplyFragmentAsync(fragment.ToJsonString()),
            answeredOnceWritten: new JsonObject { ["relationship"] = id.ToString() });
    }

    [McpServerTool(Name = "delete_relationship", Title = "Remove a relationship", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "Removes one relationship; the Things at its ends stay. The records the platform keeps of service calls and of states "
        + "are refused. " + AgreedChange.HowAChangeIsAgreed
        + "It can be undone only in part: relate makes a new relationship without the values of the old one, which the answer "
        + "gives under change.valuesThatGo.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/relationships/{id:guid}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("DELETE /api/relationships/{id:guid}")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> DeleteRelationshipAsync(
        RequestContext<CallToolRequestParams> call,
        [Description(WhichRelationship)] string relationship,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var found = await FindAsync(change, relationship);
        await RefuseARecordOfThePlatformAsync(change.Mycelium, found.PredicateId);

        var shown = Shown("remove a relationship", found.Subject, found.Predicate, found.Target);
        shown["valuesThatGo"] = new JsonObject(found.Held.GetProperty("Properties").EnumerateObject()
            .Where(value => !IsWrittenAboutACall(value.Name))
            .Select(value => KeyValuePair.Create(value.Name, JsonNode.Parse(value.Value.GetRawText()))));
        return await change.WriteAsync(
            shown, $"remove relationship {found.Id}, {QuotedText.Of(found.Predicate)} from Thing {found.Subject.Id} to Thing {found.Target.Id}",
            () => AgreedChange.UnlessGoneAsync(change.Mycelium.DeleteRelationshipAsync(found.Id)));
    }

    [McpServerTool(Name = "set_relationship_value", Title = "State a value on a relationship", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "States a value for one property of a relationship, and adds the property where the relationship does not have it. "
        + AgreedChange.HowAChangeIsAgreed
        + "The answer gives the earlier value under change.from. To put the change back: where change.held is own, state that value "
        + "again; where it is inheritedOnly or notHeld, use delete_relationship_value.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/relationships/{id:guid}")]
    [ReachesRoute("GET /api/relationships/{id:guid}/properties/by-path/{*path}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("PUT /api/relationships/{id:guid}/properties")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> SetRelationshipValueAsync(
        RequestContext<CallToolRequestParams> call,
        [Description(WhichRelationship)] string relationship,
        [Description(WhichProperty)] string property,
        [Description(AgreedChange.ValueToState)] JsonElement value,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        RefuseWhatThePlatformWrites(property);
        var type = AgreedChange.TypeOf(property, value);
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var found = await FindAsync(change, relationship);
        var held = await ValueHeldAsync(change, found.Id, property);
        if (held?.Value is { } now && InputWriteTools.KindOf(now.ValueKind) is { } holds && InputWriteTools.KindOf(value.ValueKind) is { } given && holds != given)
            throw new McpException($"{QuotedText.Of(property)} holds {holds}, and the value given is {given}.");

        var shown = Shown("state a value", found.Subject, found.Predicate, found.Target);
        shown["property"] = property;
        shown["held"] = held is null ? "notHeld" : held.IsInherited ? "inheritedOnly" : "own";
        shown["from"] = held?.Value is { } earlier ? JsonNode.Parse(earlier.GetRawText()) : null;
        shown["to"] = JsonNode.Parse(value.GetRawText());
        return await change.WriteAsync(
            shown, $"state {QuotedText.Of(property)} as {value.GetRawText()} on relationship {found.Id}",
            () => change.Mycelium.SetRelationshipPropertyAsync(found.Id, property, type, value));
    }

    [McpServerTool(Name = "delete_relationship_value", Title = "Remove a value from a relationship", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "Removes the value a relationship itself has for one property. " + AgreedChange.HowAChangeIsAgreed
        + "The answer gives the value removed under change.from, and set_relationship_value states it again.")]
    [RequiresPolicy(MyceliumPolicy.WritePropertyFact)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/relationships/{id:guid}")]
    [ReachesRoute("GET /api/relationships/{id:guid}/properties/by-path/{*path}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("DELETE /api/relationships/{id:guid}/properties/{name}")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> DeleteRelationshipValueAsync(
        RequestContext<CallToolRequestParams> call,
        [Description(WhichRelationship)] string relationship,
        [Description(WhichProperty)] string property,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        RefuseWhatThePlatformWrites(property);
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var found = await FindAsync(change, relationship);
        if (await ValueHeldAsync(change, found.Id, property) is not { IsInherited: false } held)
            throw new McpException($"The relationship has no value of its own for {QuotedText.Of(property)}, so there is nothing to remove.");

        var shown = Shown("remove a value", found.Subject, found.Predicate, found.Target);
        shown["property"] = property;
        shown["from"] = held.Value is { } removed ? JsonNode.Parse(removed.GetRawText()) : null;
        return await change.WriteAsync(
            shown, $"remove {QuotedText.Of(property)} from relationship {found.Id}",
            () => AgreedChange.UnlessGoneAsync(change.Mycelium.DeleteRelationshipPropertyAsync(found.Id, property)));
    }

    internal static async Task RefuseARecordOfThePlatformAsync(MyceliumClient mycelium, Guid predicate)
    {
        foreach (var role in new[] { ServiceCalls.CallRecordRole, StateRecordRole })
            if (await mycelium.GetThingBoundByAsync(role) is { } records && records.GetProperty("Id").GetGuid() == predicate)
                throw new McpException("The platform alone makes and removes relationships along this predicate: they are its records of service calls or of states.");
    }

    internal sealed record Found(Guid Id, NamedThing Subject, Guid PredicateId, string Predicate, NamedThing Target, JsonElement Held);

    internal static JsonObject Shown(Found along) => new()
    {
        ["id"] = along.Id.ToString(), ["subject"] = AgreedChange.Shown(along.Subject), ["predicate"] = along.Predicate,
        ["target"] = AgreedChange.Shown(along.Target),
    };

    internal static async Task<Found> FindAsync(AgreedChange change, string relationship)
    {
        if (!Guid.TryParse(relationship, out var id)) throw new McpException(ThingTools.RelationshipByIdentifier);
        if (await change.Mycelium.GetRelationshipAsync(id) is not { } held)
            throw new McpException("No relationship with that identifier can be read in this model.");
        if (change.Personal.Touches(held)) throw new McpException(PersonalDetails.RelationshipRefusal);

        Guid End(string name) => held.GetProperty(name).GetGuid();
        var (subject, predicate, target) = (End("SubjectId"), End("PredicateId"), End("TargetId"));
        var names = await ThingRelationships.NamesOfAsync(change.Mycelium, new HashSet<Guid> { subject, predicate, target });
        NamedThing Named(Guid thing) => new(thing, names.GetValueOrDefault(thing, thing.ToString()));
        return new Found(id, Named(subject), predicate, Named(predicate).Name, Named(target), held);
    }

    private static Task<PropertyAtPath?> ValueHeldAsync(AgreedChange change, Guid relationship, string property) =>
        AgreedChange.HeldAsync(property, () => change.Mycelium.GetRelationshipPropertyByPathAsync(relationship, property));

    private static JsonObject Shown(string write, NamedThing subject, string predicate, NamedThing target) => new()
    {
        ["write"] = write, ["subject"] = AgreedChange.Shown(subject), ["predicate"] = predicate, ["target"] = AgreedChange.Shown(target),
    };

    private static bool IsWrittenAboutACall(string property) => property.StartsWith(WhatThePlatformWritesAboutACall, StringComparison.Ordinal);

    internal static void RefuseWhatThePlatformWrites(string property)
    {
        if (IsWrittenAboutACall(property))
            throw new McpException($"{QuotedText.Of(property)} is written by the platform about a service call, so it is not changed here.");
    }
}
