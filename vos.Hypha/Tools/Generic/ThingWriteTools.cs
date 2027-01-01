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

public sealed record RelationshipToMake(
    [property: Description("The predicate, by its name or its identifier.")] string Predicate,
    [property: Description("The Thing at the other end, by its identifier or its name.")] string Thing,
    [property: Description("outgoing where the new Thing is the subject, incoming where it is the target. Outgoing where left out.")] string? Direction = null);

[McpServerToolType]
public sealed class ThingWriteTools(ModelClients clients, ILogger<ActivityReport> reportLogger)
{
    [McpServerTool(Name = "create_thing", Title = "Add a Thing", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description(
        "Adds a Thing of a kind, with values and relationships, in one write: where the platform refuses any part, nothing is "
        + "added. " + AgreedChange.HowAChangeIsAgreed
        + "The preview names the Things of the kind that already have the name, in alreadyNamedSo, and under calls each service "
        + "a relationship calls; a call cannot be taken back. delete_thing removes the Thing again.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("GET /api/things/{id:guid}/properties/by-path/{*path}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("POST /api/model/fragment")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> CreateThingAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The name of the new Thing.")] string name,
        [Description("The kind it is, by its name or its identifier.")] string kind,
        [Description(InputWriteTools.Why)] string? reason,
        [Description("The values it states, by the name of the property: each a number, text, or true or false.")] Dictionary<string, JsonElement>? values = null,
        [Description("The relationships it is made with, besides being of its kind.")] RelationshipToMake[]? relationships = null,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        RefuseAnEmptyName(name);
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var ofKind = await change.FindAsync(kind);
        var id = Guid.NewGuid();
        var shown = new JsonObject { ["write"] = "add a Thing", ["name"] = name, ["kind"] = AgreedChange.Shown(ofKind) };
        if (await NamedSoAsync(change, ofKind, name) is { Count: > 0 } namedSo)
            shown["alreadyNamedSo"] = new JsonArray([.. namedSo.Select(one => (JsonNode)one)]);

        var stated = await StatedAsync(change, ofKind, values ?? []);
        if (stated.Count > 0) shown["values"] = Typed(stated, "type");

        var made = new JsonArray(Relationship(id, (await change.FindAsync("is")).Id, ofKind.Id));
        var shownRelationships = new JsonArray();
        foreach (var asked in relationships ?? [])
        {
            var outgoing = IsOutgoing(asked.Direction);
            var predicate = await change.FindAsync(asked.Predicate);
            await RelationshipWriteTools.RefuseARecordOfThePlatformAsync(change.Mycelium, predicate.Id);
            var other = await change.FindAsync(asked.Thing);
            made.Add((JsonNode)(outgoing ? Relationship(id, predicate.Id, other.Id) : Relationship(other.Id, predicate.Id, id)));
            var shownRelationship = new JsonObject
            {
                ["predicate"] = predicate.Name,
                ["direction"] = outgoing ? RelationshipDirection.Outgoing : RelationshipDirection.Incoming,
                ["thing"] = AgreedChange.Shown(other),
            };
            if (await ServiceCalledByRelating.OfAsync(change.Mycelium, predicate.Id) is { } called) shownRelationship["calls"] = called.Shown();
            shownRelationships.Add((JsonNode)shownRelationship);
        }
        if (shownRelationships.Count > 0) shown["relationships"] = shownRelationships;

        var fragment = new JsonObject
        {
            ["Name"] = name,
            ["Things"] = new JsonArray(new JsonObject { ["Id"] = id.ToString(), ["Name"] = name, ["Properties"] = Typed(stated, "typeInfo") }),
            ["Relationships"] = made,
        };
        return await change.WriteAsync(
            shown, $"add the Thing {QuotedText.Of(name)} of the kind {ofKind.Id} as Thing {id}",
            () => change.Mycelium.ApplyFragmentAsync(fragment.ToJsonString()),
            answeredOnceWritten: new JsonObject { ["thing"] = AgreedChange.Shown(new NamedThing(id, name)) });
    }

    [McpServerTool(Name = "rename_thing", Title = "Rename a Thing", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description(
        "Gives a Thing another name. It keeps its identifier, its values and its relationships. " + AgreedChange.HowAChangeIsAgreed
        + "Conditions, worked-out figures and pages find a kind, a predicate and a property by its name. Where the old name is "
        + "one of these, askedForByTheOldName says who asks for it; those no longer find it once it is renamed. A reader not "
        + "listed may ask for it too. The answer gives the earlier name under change.from, and renaming back restores it.")]
    [RequiresPolicy(MyceliumPolicy.EditorOrAdmin)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("GET /api/model/declarations")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("PUT /api/things/{id:guid}/name")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> RenameThingAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The Thing, by its identifier or its name.")] string thing,
        [Description("The new name.")] string name,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        RefuseAnEmptyName(name);
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var found = await change.FindAsync(thing);
        var shown = new JsonObject { ["write"] = "rename", ["thing"] = found.Id.ToString(), ["from"] = found.Name, ["to"] = name };
        if (await AskedForByNameAsync(change.Mycelium, found.Name) is { Count: > 0 } askedFor) shown["askedForByTheOldName"] = askedFor;

        return await change.WriteAsync(
            shown, $"rename Thing {found.Id} from {QuotedText.Of(found.Name)} to {QuotedText.Of(name)}",
            () => AgreedChange.UnlessGoneAsync(change.Mycelium.RenameThingAsync(found.Id, name)));
    }

    [McpServerTool(Name = "add_property", Title = "Add a property to a Thing", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description(
        "Adds a property a Thing neither has nor inherits, with a value. For a property it has or inherits, use set_input. "
        + AgreedChange.HowAChangeIsAgreed + "reset_input removes the property again.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("GET /api/things/{id:guid}/properties/by-path/{*path}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("POST /api/things/{id:guid}/properties")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> AddPropertyAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The Thing, by its identifier or its name.")] string thing,
        [Description("The name of the new property.")] string property,
        [Description(AgreedChange.ValueToState)] JsonElement value,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        RefuseAnEmptyName(property);
        var type = AgreedChange.TypeOf(property, value);
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var found = await change.FindAsync(thing);
        if (await AgreedChange.HeldAsync(property, () => change.Mycelium.GetThingPropertyByPathAsync(found.Id, property)) is not null)
            throw new McpException($"{QuotedText.Of(found.Name)} already has or inherits {QuotedText.Of(property)}. Use set_input to state its value.");

        var shown = new JsonObject
        {
            ["write"] = "add a property", ["thing"] = AgreedChange.Shown(found), ["property"] = property,
            ["value"] = JsonNode.Parse(value.GetRawText()), ["type"] = type,
        };
        return await change.WriteAsync(
            shown, $"add {QuotedText.Of(property)} as {value.GetRawText()} to Thing {found.Id}",
            () => change.Mycelium.AddPropertyAsync(found.Id, property, type, value));
    }

    [McpServerTool(Name = "delete_thing", Title = "Remove a Thing", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "Removes one Thing with every relationship it takes part in. It cannot be undone: no tool brings the Thing back. Its past "
        + "stays readable with read_at, where retracted is asked for. The Things it relates to stay, also those it contains. "
        + AgreedChange.HowAChangeIsAgreed
        + "The preview counts the relationships that go, by predicate and direction, and names the Things at their other ends up "
        + "to the usual limit; for a kind it says how many Things are of it.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/things/{id:guid}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("DELETE /api/things/{id:guid}")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> DeleteThingAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The Thing, by its identifier or its name.")] string thing,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var found = await change.FindAsync(thing);
        var going = await ThingRelationships.OfAsync(change.Mycelium, found.Id);
        var shown = new JsonObject
        {
            ["write"] = "remove a Thing", ["thing"] = AgreedChange.Shown(found),
            ["relationshipsThatGo"] = ThatGo(change.Personal, found.Id, going),
            ["stays"] = "The Things it relates to stay in the model without it, also those it contains.",
            ["cannotBeUndone"] = true,
        };
        if (await change.Mycelium.GetThingAsync(found.Id) is { } held && held.IsTrue("IsArchetype"))
        {
            var ofTheKind = await change.Mycelium.GetThingsWithCountAsync(new ThingListNarrowing(Type: found.Name, Limit: 1));
            shown["thingsOfTheKind"] = ofTheKind.Matched ?? ofTheKind.Things.GetArrayLength();
        }

        return await change.WriteAsync(
            shown, $"remove the Thing {QuotedText.Of(found.Name)}, {found.Id}, with {going.Held} relationships",
            () => AgreedChange.UnlessGoneAsync(change.Mycelium.DeleteThingAsync(found.Id)),
            restsOn: string.Join(',', going.Relationships.Select(each => each.Id)));
    }

    private static void RefuseAnEmptyName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new McpException("Give a name that is not empty.");
    }

    private static bool IsOutgoing(string? direction) => direction switch
    {
        null or RelationshipDirection.Outgoing => true,
        RelationshipDirection.Incoming => false,
        _ => throw new McpException(
            $"A new relationship is {RelationshipDirection.Outgoing} or {RelationshipDirection.Incoming}, and {QuotedText.Of(direction)} is neither."),
    };

    private static JsonObject Relationship(Guid subject, Guid predicate, Guid target) =>
        new() { ["Subject"] = subject.ToString(), ["Predicate"] = predicate.ToString(), ["Target"] = target.ToString() };

    private static async Task<IReadOnlyList<string>> NamedSoAsync(AgreedChange change, NamedThing kind, string name) =>
    [
        .. (await change.Mycelium.GetThingsAsync(new ThingListNarrowing(Type: kind.Name, NameContains: name))).EnumerateArray()
            .Where(thing => thing.GetProperty("Name").GetString() == name)
            .Select(thing => thing.GetProperty("Id").GetString()!)
            .Where(id => !change.Personal.Holds(id))
            .Order(StringComparer.Ordinal),
    ];

    private sealed record Stated(string Property, JsonElement Value, string Type);

    private static async Task<IReadOnlyList<Stated>> StatedAsync(
        AgreedChange change, NamedThing kind, IReadOnlyDictionary<string, JsonElement> values)
    {
        var stated = new List<Stated>();
        foreach (var (property, value) in values)
        {
            var typeOfTheValue = AgreedChange.TypeOf(property, value);
            var declared = (await AgreedChange.HeldAsync(property, () => change.Mycelium.GetThingPropertyByPathAsync(kind.Id, property)))?.Type;
            if (declared is not null && PropertyTypeNames.IsWorkedOut(declared))
                throw new McpException($"{QuotedText.Of(property)} is a derived property: the platform works it out, so no value can be stated for it.");
            stated.Add(new Stated(property, value, declared ?? typeOfTheValue));
        }
        return stated;
    }

    private static JsonObject Typed(IEnumerable<Stated> stated, string nameOfTheType) =>
        new(stated.Select(each => KeyValuePair.Create(
            each.Property, (JsonNode?)new JsonObject { [nameOfTheType] = each.Type, ["value"] = JsonNode.Parse(each.Value.GetRawText()) })));

    private static async Task<JsonArray> AskedForByNameAsync(MyceliumClient mycelium, string name)
    {
        var asked = new JsonArray();
        if (await mycelium.GetModelDeclarationsAsync() is not { } answered) return asked;

        var declarations = answered.GetProperty("Declarations");
        foreach (var (section, what) in new[] { ("Archetypes", "a kind"), ("Predicates", "a predicate"), ("Properties", "a property") })
            foreach (var declared in declarations.GetProperty(section).EnumerateArray().Where(one => one.GetProperty("Name").GetString() == name))
                asked.Add((JsonNode)new JsonObject { ["as"] = what, ["readBy"] = JsonNode.Parse(declared.GetProperty("ReadBy").GetRawText()) });
        return asked;
    }

    private static JsonArray ThatGo(PersonalDetails personal, Guid thing, RelationshipsOfAThing going)
    {
        string NameOf(Guid id) => personal.Holds(id) ? PersonalDetails.Withheld : going.Names.GetValueOrDefault(id, id.ToString());

        var leftToName = ListingLimits.Default;
        var groups = new JsonArray();
        foreach (var group in going.Relationships.GroupBy(each => (each.PredicateId, Outgoing: each.SubjectId == thing)))
        {
            var named = group.Take(leftToName).Select(each => (JsonNode)NameOf(group.Key.Outgoing ? each.TargetId : each.SubjectId)).ToArray();
            leftToName -= named.Length;
            groups.Add((JsonNode)new JsonObject
            {
                ["predicate"] = NameOf(group.Key.PredicateId),
                ["direction"] = group.Key.Outgoing ? RelationshipDirection.Outgoing : RelationshipDirection.Incoming,
                ["count"] = group.Count(), ["things"] = new JsonArray(named),
            });
        }
        return groups;
    }
}
