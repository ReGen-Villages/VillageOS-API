using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using vos.Hypha.Https;
using vos.PlatformClient;

namespace vos.Hypha.Registry;

public static class ToolListing
{
    public const string NotAvailable = "This tool is not available to the key this server was given.";

    public static IMcpServerBuilder ListingOnlyWhatTheCallerMayUse(this IMcpServerBuilder builder) =>
        builder.WithRequestFilters(filters =>
        {
            filters.AddListToolsFilter(next => async (context, cancellationToken) =>
            {
                var listed = await next(context, cancellationToken);
                var caller = await context.Services!.GetRequiredService<CallerSource>().ReadAsync();
                var tools = context.Services!.GetServices<McpServerTool>()
                    .ToDictionary(tool => tool.ProtocolTool.Name);

                var available = new List<Tool>();
                foreach (var tool in listed.Tools)
                    if (tools.TryGetValue(tool.Name, out var declared)
                        && await IsAvailableAsync(declared, caller, context.Services!))
                        available.Add(tool);

                listed.Tools = available;
                return listed;
            });

            filters.AddCallToolFilter(next => async (context, cancellationToken) =>
            {
                try
                {
                    if (context.MatchedPrimitive is not McpServerTool tool)
                        return Refusal(NotAvailable);

                    var callers = context.Services!.GetRequiredService<CallerSource>();
                    var caller = ModelAskedIn(context.Params) is { } named
                        ? await callers.ReadAsync(await context.Services!.GetRequiredService<ModelClients>().ForAsync(named))
                        : await callers.ReadAsync();
                    if (!await IsAvailableAsync(tool, caller, context.Services!))
                        return Refusal(NotAvailable);

                    return await next(context, cancellationToken);
                }
                catch (ModelNotNamedException refused)
                {
                    return Refusal(NameAModel(refused.Models));
                }
                catch (Exception refused) when (refused is HttpRequestException or KeyRefusedException or ModelNotReachedException)
                {
                    return Refusal(OperatorMessage.For(refused));
                }
            });
        });

    private static string NameAModel(IEnumerable<ReachableModel> models) =>
        $"This key reaches more than one model; name one with `{ModelClients.Parameter}`: "
        + string.Join(", ", models.Select(model => $"{model.Name} ({model.Id})")) + ".";

    private static string? ModelAskedIn(CallToolRequestParams? call) =>
        call?.Arguments is { } arguments
        && arguments.TryGetValue(ModelClients.Parameter, out var model)
        && model.ValueKind == System.Text.Json.JsonValueKind.String
            ? model.GetString()
            : null;

    internal static async Task<bool> AreAvailableAsync(IEnumerable<string> names, Caller caller, IServiceProvider services)
    {
        var tools = services.GetServices<McpServerTool>().ToDictionary(tool => tool.ProtocolTool.Name);
        foreach (var name in names)
            if (!tools.TryGetValue(name, out var tool) || !await IsAvailableAsync(tool, caller, services))
                return false;

        return true;
    }

    // A tool the registry can read no condition for is offered to nobody, whatever route it arrived by.
    private static async Task<bool> IsAvailableAsync(McpServerTool tool, Caller caller, IServiceProvider services)
    {
        if (!HttpsServer.Reads(tool) && services.GetService<ConnectionScope>() is { MayWrite: false })
            return false;

        var conditions = tool.Metadata.OfType<ListingConditionAttribute>().ToList();
        foreach (var condition in conditions)
            if (!await condition.HoldsForAsync(caller, services))
                return false;

        return conditions.Count > 0;
    }

    private static CallToolResult Refusal(string reason) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = reason }],
    };
}
