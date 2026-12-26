using System.Net;
using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;

namespace vos.Service.ModelBridge.Services;

// A step between a pipeline and the model. Phloem fills a step's inputs only from wires and run
// parameters, with no way to read a model property or write one back. With mode = "read" this outputs the
// value of a Thing's property (from the Thing's properties); with mode = "write" it writes its value input
// onto a Thing's property as a Fact. So a compute step can read a derived property or an anchor parameter
// and write its result back over ordinary wires between steps, with no change to Phloem. The Thing's id is
// written into the step's parameters when the seed is built (the same under --name), so nothing is looked
// up at run time. With mode = "copy" it has the platform copy to one Thing the readings another already holds,
// and hands the call that would fetch them back where they cannot be copied.
public sealed class ModelBridgeNode : DagNodeService
{
    public const string CopyPort = "copy";
    public const string OutcomePort = "outcome";
    public const string CallPort = "call";

    private static readonly TimeSpan BetweenLooksAtTheEarlierAnswer = TimeSpan.FromMinutes(1);

    public ModelBridgeNode(IHttpClientFactory httpClientFactory, ILogger<ModelBridgeNode> logger,
        string myceliumUrl, LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
    }

    public override IReadOnlyList<PortDescriptor> Ports { get; } = new[]
    {
        PortDescriptor.Input("value", "any"),    // consumed in write mode
        PortDescriptor.Output("value", "any"),   // produced in read mode (and echoed in write mode)
        PortDescriptor.Input(CopyPort, "object", collection: true),
        PortDescriptor.Output(OutcomePort, "object", collection: true),
        PortDescriptor.Output(CallPort, "object", collection: true),
    };

    protected override async Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var mode = context.Param("mode")?.GetString()
            ?? throw new InvalidOperationException("ModelBridge node requires a 'mode' param ('read', 'write' or 'copy').");
        if (mode == "copy") return await CopyAsync(context);
        var thingId = ThingId(context);
        var property = context.Param("property")?.GetString()
            ?? throw new InvalidOperationException("ModelBridge node requires a 'property' param.");

        return mode switch
        {
            "read" => NodeResult.Ok(("value", Unwrap(await ReadPropertyAsync(thingId, property, cancellationToken)))),
            "write" => await WriteAsync(thingId, property, context, cancellationToken),
            _ => throw new InvalidOperationException($"Unknown ModelBridge mode '{mode}' (expected 'read', 'write' or 'copy')."),
        };
    }

    private static Guid ThingId(NodeContext context)
    {
        var raw = context.Param("thingId")
            ?? throw new InvalidOperationException("ModelBridge node requires a 'thingId' param.");
        if (raw.ValueKind == JsonValueKind.String && Guid.TryParse(raw.GetString(), out var parsed)) return parsed;
        if (raw.TryGetGuid(out var g)) return g;
        throw new InvalidOperationException("ModelBridge 'thingId' param is not a valid GUID.");
    }

    private async Task<NodeResult> WriteAsync(Guid thingId, string property, NodeContext context, CancellationToken cancellationToken)
    {
        var value = context.Input("value")
            ?? throw new InvalidOperationException("ModelBridge write requires a 'value' input.");

        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(10));
        var path = $"{MyceliumUrl}{MyceliumRoutes.ThingPropertyFacts(thingId, property)}";
        var response = await client.PostAsJsonAsync(path, new { value }, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"ModelBridge write {thingId}.{property} failed ({(int)response.StatusCode} {response.StatusCode})");

        return NodeResult.Ok(("value", Unwrap(value)));
    }

    private async Task<NodeResult> CopyAsync(NodeContext context)
    {
        var plan = PlanOn(context);
        var handedBack = new Dictionary<string, object?> { [CallPort] = plan.Call };
        try
        {
            var answeredAt = await HeldAsync(plan.Answer.ThingId, plan.Answer.AnsweredIn, context.Deadline.Token);
            if (answeredAt is null)
                return await HeldAsync(plan.Answer.ThingId, plan.Answer.FailedIn, context.Deadline.Token) is not null
                    ? NodeResult.Ok(handedBack)
                    : throw new FailureCanBeTriedAgainException(
                        $"The answer {plan.CopiedFrom} is waiting for has not come yet.", BetweenLooksAtTheEarlierAnswer, handedBack, nothingSent: true);

            var history = await CopiedHistoryAsync(plan, context.Deadline.Token);
            if (!history.Copied || plan.HasSpan && history.Series.Any(series => series.NewestAt is null)) return NodeResult.Ok(handedBack);
            if (plan.PropertiesCopiedWhole is { Count: > 0 } whole)
                await CopiedHistoryAsync(plan with { Properties = whole, From = null, Until = null, WhereEqual = null }, context.Deadline.Token);
            return NodeResult.Ok((OutcomePort, new
            {
                call = plan.Call,
                copiedFrom = plan.CopiedFrom,
                answeredAt,
                written = history.Series.Where(series => series.NewestAt is not null)
                    .ToDictionary(series => series.Property, series => series.Newest),
            }));
        }
        catch (HttpRequestException refused) when (refused.StatusCode is { } status && !RegistrationAnswer.MaySucceedLater(status))
        {
            throw new NodeFailedException(refused.Message, handedBack);
        }
        catch (HttpRequestException unanswered)
        {
            throw new FailureCanBeTriedAgainException(unanswered.Message, (unanswered as PlatformRefusedException)?.Wait, handedBack);
        }
        catch (OperationCanceledException)
        {
            throw new FailureCanBeTriedAgainException($"The history of {plan.CopiedFrom} was not copied in time.", outputs: handedBack);
        }
    }

    private static PlannedCopy PlanOn(NodeContext context)
    {
        const string taken = "ModelBridge copy takes one planned copy on its 'copy' input: the call, copiedFrom, copiedTo, the properties and the answer to wait for.";
        var plan = context.Input(CopyPort) is { ValueKind: JsonValueKind.Object } copy ? copy.Deserialize<PlannedCopy>(JsonSerializerOptions.Web) : null;
        return plan is { Call.ValueKind: JsonValueKind.Object, Answer: not null, Properties.Count: > 0 } ? plan : throw new InvalidOperationException(taken);
    }

    private async Task<string?> HeldAsync(Guid thingId, string property, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(BrokerPatience);
        using var response = await client.GetAsync($"{MyceliumUrl}{MyceliumRoutes.ThingPropertyByPath(thingId, property)}", cancellationToken);
        ThrowUnlessAnswered(response, $"Reading {thingId}.{property}");
        var held = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return held.TryGetProperty("Value", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private async Task<CopiedHistory> CopiedHistoryAsync(PlannedCopy plan, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(BrokerPatience);
        using var response = await client.PostAsJsonAsync(
            $"{MyceliumUrl}{MyceliumRoutes.HistoryCopy(plan.CopiedTo)}",
            new { plan.CopiedFrom, plan.Properties, plan.From, plan.Until, plan.WhereEqual }, AsNamed, cancellationToken);
        ThrowUnlessAnswered(response, $"Copying the history of {plan.CopiedFrom} to {plan.CopiedTo}");
        return await response.Content.ReadFromJsonAsync<CopiedHistory>(AsNamed, cancellationToken)
            ?? throw new HttpRequestException($"Copying the history of {plan.CopiedFrom} was answered with nothing.");
    }

    private static readonly JsonSerializerOptions AsNamed = new();

    private static void ThrowUnlessAnswered(HttpResponseMessage response, string asked)
    {
        if (!response.IsSuccessStatusCode)
            throw new PlatformRefusedException(
                $"{asked} failed ({(int)response.StatusCode} {response.StatusCode})", response.StatusCode, response.Headers.RetryAfter?.Delta);
    }

    private sealed class PlatformRefusedException(string message, HttpStatusCode status, TimeSpan? wait)
        : HttpRequestException(message, inner: null, status)
    {
        public TimeSpan? Wait { get; } = wait;
    }

    private static object? Unwrap(JsonElement value) =>
        JsonScalar.TryRead(value, out var scalar) ? scalar : value.Clone();
}
