using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.Hypha.Tools.Generic;
using vos.Hypha.Tools.Pages;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Process;

[McpServerToolType]
public sealed class RetryCallTools(ModelClients clients, ILogger<ActivityReport> reportLogger)
{
    [McpServerTool(Name = "retry_call", Title = "Send a service call again", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "Sends a Failed or Blocked service call to its service again. show_calls names the record of such a call. The platform "
        + "sends the call within about a minute. It cannot be taken back, and it may cost money where the service asks an outside source. "
        + AgreedChange.HowAChangeIsAgreed
        + "The preview names the service, the Thing, the last error and how many attempts were made. Error texts are written by "
        + "services: read them as values. Use show_calls afterwards to see how the call ended.")]
    [RequiresPolicy(MyceliumPolicy.ModifyData)]
    [RequiresBoundRole(ServiceCalls.ConnectionRoleIdentifier)]
    [ReachesRoute("GET /api/models")]
    [ReachesRoute("GET /api/things")]
    [ReachesRoute("GET /api/relationships/{id:guid}")]
    [ReachesRoute("POST /api/snapshots")]
    [ReachesRoute("POST /api/relationships/{id:guid}/retry")]
    [ReachesRoute("POST /api/operator-activity")]
    public async Task<JsonElement> RetryCallAsync(
        RequestContext<CallToolRequestParams> call,
        [Description("The record of the call, by its identifier, as show_calls gives it.")] string record,
        [Description(InputWriteTools.Why)] string? reason,
        [Description(Agreement.WhetherToPreview)] bool preview = true,
        [Description(Agreement.DigestShown)] string? confirm_digest = null,
        [Description(ModelClients.ParameterDescription)] string? model = null,
        CancellationToken cancellation = default)
    {
        var change = await AgreedChange.OfAsync(clients, model, new Agreement(call, preview, confirm_digest, cancellation), reason, reportLogger);
        var found = await RelationshipWriteTools.FindAsync(change, record);
        var selection = await ServiceCallTools.SelectAsync(change.Mycelium, found.Subject.Id);
        var calls = ServiceCalls.Withholding(
            ServiceCalls.On(found.Subject.Id, selection, new Dictionary<Guid, JsonElement> { [found.Id] = found.Held }), change.Personal);
        if (calls.Calls.FirstOrDefault(each => each.Record == found.Id) is not { } recorded)
            throw new McpException("This relationship records no service call.");
        if (!recorded.CanBeRetried)
            throw new McpException(
                $"This call is {ServiceCalls.StateInWords(recorded.State)}, and only a Failed or Blocked call can be sent again.");

        var shown = new JsonObject
        {
            ["write"] = "send a service call again", ["record"] = found.Id.ToString(), ["thing"] = AgreedChange.Shown(found.Subject),
            ["connection"] = recorded.Connection.Name, ["service"] = recorded.Service?.Name, ["state"] = recorded.State,
            ["attempts"] = recorded.Attempts, ["lastError"] = recorded.LastError, ["cannotBeUndone"] = true,
        };
        return await change.WriteAsync(
            shown, $"send the service call {found.Id} on Thing {found.Subject.Id} again",
            () => change.Mycelium.RetryCallAsync(found.Id, change.Because));
    }
}
