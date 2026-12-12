using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.Pages;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Pages;

[McpServerToolType]
public sealed class InputWriteTools(ModelClients clients, PageReader reader, ILogger<ActivityReport> reportLogger)
{
    public const int MostThingsCounted = 500;

    private const string WhichInput = "The input, by the name of its property, as list_inputs gives it under term.";
    private const string Why = "Why the change is made, in the person's words; reported to the operator activity record with the write. At most 500 characters.";
    private const string WhetherToPreview = "True to answer what would be written without writing it; false to write it once agreed.";
    private const string DigestShown = "The digest a call answered with, where the person was shown the change and agreed to it.";
    private const string WhetherOutsideBounds =
        "True to write a value outside the input's declared bounds where the chat application cannot ask the person. The preview names such a value.";
    private const string HowAChangeIsAgreed =
        "With preview true, the default, it answers exactly what would be written, the Thing's figures and states now, and a "
        + "digest, and writes nothing. With preview false it writes only once the person has agreed: where the chat application "
        + "cannot ask the person, show them the preview and call again with confirm_digest set to the digest. If what was "
        + "shown changed in between, the change is shown again with a new digest. The answer gives the figures and states before and "
        + "after, the write's sequence number, and whether the reason was kept in the operator activity record.";

    private static readonly JsonSerializerOptions s_shownIndented = new() { WriteIndented = true };

    [McpServerTool(Name = "set_input", Title = "State an input on one Thing", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description(
        "States a value for one input on one Thing, as a fact, over any value the Thing inherits. " + HowAChangeIsAgreed
        + " An input that takes Observations only, a derived property, a value of the wrong type and a property the Thing "
        + "neither carries nor inherits are each refused in words. The answer reports the value the input held before as "
        + "composed.from. To put the change back: where composed.held is inheritedOnly or notHeld, the Thing stated no "
        + "value of its own, and reset_input removes the value so the inherited one returns; otherwise call set_input "
        + "again with that value.")]
    [RequiresPolicy(MyceliumPolicy.WritePropertyFact)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute(PageReadRoutes.ThingsInAStateRoute)]
    [ReachesRoute(PageReadRoutes.RangesOfAThingRoute)]
    [ReachesRoute(PageReadRoutes.AggregateRoute)]
    [ReachesRoute(PageReadRoutes.ReduceRoute)]
    [ReachesRoute(PageReadRoutes.ServiceEndpointRoute)]
    [ReachesRoute("POST /api/things/{id:guid}/properties/{property}/facts")]
    [ReachesRoute("POST /api/operator-activity")]
    public Task<JsonElement> SetInputAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The Thing, by its identifier or its name.")] string thing,
        [Description(WhichInput)] string input,
        [Description("The value to state: a number, text, or true or false, as the input holds now.")] JsonElement value,
        [Description(Why)] string? reason,
        [Description(WhetherToPreview)] bool preview = true,
        [Description(DigestShown)] string? confirm_digest = null,
        [Description(WhetherOutsideBounds)] bool outside_bounds = false,
        [Description(InputTools.WhichLanguage)] string? language = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default) =>
        PageTools.InWordsAsync(async () =>
        {
            var asked = await AskedAsync(call, thing, input, reason, preview, confirm_digest, outside_bounds, language, model, cancellation);
            if (asked.IsKind)
                throw new McpException($"{asked.Name} is a kind, and a value stated on it is taken by every Thing that inherits it. Use set_shared_input.");

            var composed = Stating(asked, value);
            composed["thing"] = asked.Named;
            return await WrittenOnceAgreedAsync(
                asked, composed, $"state {QuotedText.Of(input)} as {value.GetRawText()} on Thing {asked.ThingId}",
                () => asked.Mycelium.WriteFactAsync(asked.ThingId, input, value));
        });

    [McpServerTool(Name = "set_shared_input", Title = "State an input on a kind", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "States a value for one input on a kind, which changes it for every Thing of the kind that states no value of its "
        + "own. The preview and the answer say how many Things take the kind's value and how many state their own; past the "
        + "most it counts, they say how many Things are of the kind. " + HowAChangeIsAgreed
        + " The answer reports the value the kind held before as composed.from. To put the change back: where "
        + "composed.held is inheritedOnly or notHeld, the kind stated no value of its own, and reset_input on the kind "
        + "removes the value so the inherited one returns; otherwise call set_shared_input again with that value.")]
    [RequiresPolicy(MyceliumPolicy.WritePropertyFact)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute(PageReadRoutes.ThingsInAStateRoute)]
    [ReachesRoute(PageReadRoutes.RangesOfAThingRoute)]
    [ReachesRoute(PageReadRoutes.AggregateRoute)]
    [ReachesRoute(PageReadRoutes.ReduceRoute)]
    [ReachesRoute(PageReadRoutes.ServiceEndpointRoute)]
    [ReachesRoute("POST /api/things/{id:guid}/properties/{property}/facts")]
    [ReachesRoute("POST /api/operator-activity")]
    public Task<JsonElement> SetSharedInputAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The kind, by its identifier or its name.")] string kind,
        [Description(WhichInput)] string input,
        [Description("The value to state: a number, text, or true or false, as the input holds now.")] JsonElement value,
        [Description(Why)] string? reason,
        [Description(WhetherToPreview)] bool preview = true,
        [Description(DigestShown)] string? confirm_digest = null,
        [Description(WhetherOutsideBounds)] bool outside_bounds = false,
        [Description(InputTools.WhichLanguage)] string? language = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default) =>
        PageTools.InWordsAsync(async () =>
        {
            var asked = await AskedAsync(call, kind, input, reason, preview, confirm_digest, outside_bounds, language, model, cancellation);
            if (!asked.IsKind)
                throw new McpException($"{asked.Name} is not a kind. Use set_input to state a value on one Thing.");

            var composed = Stating(asked, value);
            composed["kind"] = asked.Named;
            composed["thingsTakingTheValue"] = await ThingsTakingTheValueAsync(asked);
            return await WrittenOnceAgreedAsync(
                asked, composed, $"state {QuotedText.Of(input)} as {value.GetRawText()} on the kind {asked.ThingId}, for every Thing that inherits it",
                () => asked.Mycelium.WriteFactAsync(asked.ThingId, input, value));
        });

    [McpServerTool(Name = "reset_input", Title = "Remove a Thing's own value for an input", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description(
        "Removes the value a Thing states for one input, so the value it inherits returns. A Thing that states no value of its "
        + "own answers that there is nothing to reset, and nothing is written. For a kind, the preview and the answer name "
        + "the kind and say how many Things take its value and how many state their own. " + HowAChangeIsAgreed
        + " The answer reports the value removed as composed.from. To put the change back, call set_input with that "
        + "value, or set_shared_input when the value was removed from a kind.")]
    [RequiresPolicy(MyceliumPolicy.WritePropertyFact)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute(PageReadRoutes.ThingsInAStateRoute)]
    [ReachesRoute(PageReadRoutes.RangesOfAThingRoute)]
    [ReachesRoute(PageReadRoutes.AggregateRoute)]
    [ReachesRoute(PageReadRoutes.ReduceRoute)]
    [ReachesRoute(PageReadRoutes.ServiceEndpointRoute)]
    [ReachesRoute("DELETE /api/things/{id:guid}/properties/{property}")]
    [ReachesRoute("POST /api/operator-activity")]
    public Task<JsonElement> ResetInputAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The Thing, by its identifier or its name.")] string thing,
        [Description(WhichInput)] string input,
        [Description(Why)] string? reason,
        [Description(WhetherToPreview)] bool preview = true,
        [Description(DigestShown)] string? confirm_digest = null,
        [Description(InputTools.WhichLanguage)] string? language = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default) =>
        PageTools.InWordsAsync(async () =>
        {
            var asked = await AskedAsync(call, thing, input, reason, preview, confirm_digest, outsideBoundsAgreed: false, language, model, cancellation);
            var held = (string)asked.Held["held"]!;
            if (held is "inheritedOnly" or "notHeld")
            {
                var inherited = asked.Held["inheritedValue"] is { } value ? $"; it takes {value.ToJsonString()} from {asked.Held["inheritedFrom"]}." : ".";
                return PageTools.Answered(
                    new JsonObject { ["written"] = false, ["nothingToReset"] = $"{asked.Name} states no value of its own for {QuotedText.Of(input)}{inherited}" },
                    asked.Reads);
            }

            var composed = new JsonObject
            {
                ["write"] = "remove", [asked.IsKind ? "kind" : "thing"] = asked.Named, ["input"] = input, ["held"] = held,
                ["from"] = asked.Held["value"]?.DeepClone(), ["returnsTo"] = asked.Held["inheritedValue"]?.DeepClone(),
            };
            if (asked.Held["inheritedFrom"] is { } from) composed["inheritedFrom"] = from.DeepClone();
            if (asked.IsKind) composed["thingsTakingTheValue"] = await ThingsTakingTheValueAsync(asked);
            var statedOn = asked.IsKind ? $"the kind {asked.ThingId}, for every Thing that inherits it" : $"Thing {asked.ThingId}";
            return await WrittenOnceAgreedAsync(
                asked, composed, $"remove the value of {QuotedText.Of(input)} stated on {statedOn}",
                () => asked.Mycelium.RetractPropertyAsync(asked.ThingId, input));
        });

    private sealed record Asked(
        RequestContext<CallToolRequestParams> Call, MyceliumClient Mycelium, MyceliumPageReads Reads, Guid ThingId, string Input, JsonObject Held,
        string Because, bool Preview, string? DigestGiven, bool OutsideBoundsAgreed, string Language, CancellationToken Cancellation)
    {
        public string Name => (string)Held["thing"]!["name"]!;
        public bool IsKind => (bool)Held["thing"]!["isKind"]!;
        public JsonObject Named => new() { ["id"] = ThingId.ToString(), ["name"] = Name };
    }

    private async Task<Asked> AskedAsync(
        RequestContext<CallToolRequestParams> call, string thing, string input, string? reason, bool preview, string? digestGiven,
        bool outsideBoundsAgreed, string? language, string? model, CancellationToken cancellation)
    {
        var because = PressTools.ReasonGiven(reason, "A change to an input");
        var mycelium = await clients.ForAsync(model);
        var thingId = await PageTools.ThingAskedAsync(mycelium, thing);
        var reads = await MyceliumPageReads.WithholdingPersonalDetailsAsync(mycelium);
        var held = JsonNode.Parse(await reader.InputOfAsync(thingId, input, reads, cancellation))!.AsObject();
        var asked = new Asked(
            call, mycelium, reads, Guid.Parse(thingId), input, held, because, preview, digestGiven, outsideBoundsAgreed,
            language ?? InputTools.DefaultLanguage, cancellation);

        return (string?)held["cannotBeStatedBecause"] switch
        {
            null => asked,
            "derived" => throw new McpException($"{QuotedText.Of(input)} on {asked.Name} is a derived property: the platform works it out, so no value can be stated for it."),
            "observationsOnly" => throw new McpException($"{QuotedText.Of(input)} on {asked.Name} takes Observations only, so a person cannot state it."),
            _ => throw new McpException($"{asked.Name} neither carries nor inherits a property named {QuotedText.Of(input)}."),
        };
    }

    private static JsonObject Stating(Asked asked, JsonElement value)
    {
        var now = asked.Held["value"] ?? asked.Held["inheritedValue"];
        if (KindOf(value.ValueKind) is not { } given)
            throw new McpException($"{QuotedText.Of(asked.Input)} takes a number, text, or true or false. reset_input removes a value.");
        if (now is not null && KindOf(now.GetValueKind()) is { } holds && holds != given)
            throw new McpException($"{QuotedText.Of(asked.Input)} on {asked.Name} holds {holds}, and the value given is {given}.");

        var composed = new JsonObject
        {
            ["write"] = "state", ["input"] = asked.Input, ["held"] = asked.Held["held"]!.DeepClone(),
            ["from"] = asked.Held["value"]?.DeepClone(), ["to"] = JsonNode.Parse(value.GetRawText()),
        };
        if (asked.Held["inheritedFrom"] is { } from) composed["inheritedFrom"] = from.DeepClone();
        if (OutsideBounds(asked, value) is { } outside) composed["outsideBounds"] = outside;
        return composed;
    }

    private static string? KindOf(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Number => "a number",
        JsonValueKind.String => "text",
        JsonValueKind.True or JsonValueKind.False => "true or false",
        _ => null,
    };

    private static string? OutsideBounds(Asked asked, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number || asked.Held["bounds"] is not JsonObject bounds) return null;
        var stated = value.GetDouble();
        string Worded(double number) => number.ToString(CultureInfo.InvariantCulture);
        if (bounds["lowest"] is { } lowest && stated < (double)lowest)
            return $"{Worded(stated)} is below the lowest value declared for {QuotedText.Of(asked.Input)}, {Worded((double)lowest)}.";
        if (bounds["highest"] is { } highest && stated > (double)highest)
            return $"{Worded(stated)} is above the highest value declared for {QuotedText.Of(asked.Input)}, {Worded((double)highest)}.";
        return null;
    }

    // A Thing whose value comes from a narrower kind between it and this one is counted as taking this kind's value.
    private static async Task<JsonObject> ThingsTakingTheValueAsync(Asked asked)
    {
        var listed = await asked.Mycelium.GetThingsWithCountAsync(new ThingListNarrowing(Type: asked.Name, Limit: MostThingsCounted, Properties: asked.Input));
        var ofTheKind = listed.Matched ?? listed.Things.GetArrayLength();
        if (ofTheKind > MostThingsCounted) return new JsonObject { ["ofTheKind"] = ofTheKind, ["countedUpTo"] = MostThingsCounted };

        var things = listed.Things.EnumerateArray()
            .Where(thing => !(thing.TryGetProperty("IsArchetype", out var isKind) && isKind.ValueKind == JsonValueKind.True))
            .ToList();
        var statingTheirOwn = things.Count(thing => HoldsAValue(thing, asked.Input) || AnOverrideHolds(thing, "InheritedOverrides", asked.Input));
        return new JsonObject { ["count"] = things.Count - statingTheirOwn, ["statingTheirOwn"] = statingTheirOwn };
    }

    private static bool HoldsAValue(JsonElement holder, string input) =>
        holder.TryGetProperty("Properties", out var properties) && properties.ValueKind == JsonValueKind.Object
        && properties.TryGetProperty(input, out var property) && property.ValueKind == JsonValueKind.Object
        && property.TryGetProperty("value", out var value) && value.ValueKind != JsonValueKind.Null;

    private static bool AnOverrideHolds(JsonElement holder, string sets, string input) =>
        holder.TryGetProperty(sets, out var overrides) && overrides.ValueKind == JsonValueKind.Object
        && overrides.EnumerateObject().Any(set => HoldsAValue(set.Value, input) || AnOverrideHolds(set.Value, "Inherited", input));

    private async Task<JsonElement> WrittenOnceAgreedAsync(Asked asked, JsonObject composed, string described, Func<Task<long>> write)
    {
        var before = await FiguresAsync(asked, asked.Reads);
        var shown = "This change would be written:\n" + composed.ToJsonString(s_shownIndented);
        var figuresAndStatesNow = before.ToJsonString();
        JsonObject Unwritten(string digest) => new()
        {
            ["written"] = false, ["composed"] = composed.DeepClone(), ["digest"] = digest,
            ["modelSequenceNumber"] = asked.Reads.SequenceNumberLastRead, ["before"] = before.DeepClone(),
        };

        if (asked.Preview) return PageTools.Answered(Unwritten(Confirmation.DigestOf(shown, figuresAndStatesNow)), asked.Reads);

        var confirmed = await Confirmation.AskAsync(
            asked.Call, shown, destroys: true, asked.DigestGiven, asked.Cancellation, restsOn: figuresAndStatesNow);
        if (!confirmed.MayWrite)
        {
            var notWritten = Unwritten(confirmed.Digest);
            notWritten["refusal"] = confirmed.Refusal;
            return PageTools.Answered(notWritten, asked.Reads);
        }
        if (composed["outsideBounds"] is { } outside && !confirmed.PersonWasAsked && !asked.OutsideBoundsAgreed)
            throw new McpException($"{outside} Nothing was written. Call again with outside_bounds set to true to write it.");

        var report = new ActivityReport(asked.Mycelium, reportLogger);
        string Reported(string what) => $"{what}, through an assistant, because: {QuotedText.Of(asked.Because)}";
        long sequenceNumber;
        try
        {
            sequenceNumber = await write();
        }
        catch (Exception refused) when (refused is HttpRequestException or KeyRefusedException)
        {
            await report.ReportAsync(Reported(described), succeeded: false);
            throw new McpException($"The platform refused the write, and nothing was written: {refused.Message}");
        }

        var reported = await report.ReportAsync(Reported($"{described}, sequence number {sequenceNumber}"));
        var readAfter = await MyceliumPageReads.WithholdingPersonalDetailsAsync(asked.Mycelium);
        return PageTools.Answered(
            new JsonObject
            {
                ["written"] = true, ["composed"] = composed, ["sequenceNumber"] = sequenceNumber, ["before"] = before,
                ["after"] = await FiguresAsync(asked, readAfter), ["reported"] = reported,
            },
            readAfter);
    }

    private async Task<JsonNode> FiguresAsync(Asked asked, MyceliumPageReads reads) =>
        JsonNode.Parse(await reader.FiguresOfAsync(asked.ThingId.ToString(), asked.Language, reads, asked.Cancellation))!;
}
