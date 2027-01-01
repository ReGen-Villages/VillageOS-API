using System.Text.Json;

namespace vos.PlatformClient;

public sealed record StartUp(bool Ready, string Phase);

public sealed record ConnectionStatus(
    string Name, string? StartedBy, string? State, bool HasService, string? Health, bool? Running, int? FailuresInARow,
    DateTime? LastContact, long? Requests, long? Errors, double? AverageMilliseconds);

public static class PlatformStatusReads
{
    private const string Started = "Done";

    // IsLoading is false after a start-up that failed too, so only the phase tells that the platform is ready.
    public static StartUp StartUpIn(JsonElement status)
    {
        var phase = status.GetStringOrDefault("Phase", "");
        return new StartUp(phase == Started, phase);
    }

    public static async Task<IReadOnlyList<ConnectionStatus>> ConnectionsAsync(MyceliumClient mycelium)
    {
        var connections = mycelium.GetAllConnectionsAsync();
        var services = mycelium.GetAllServicesAsync();
        await Task.WhenAll(connections, services);

        var serviceOf = (await services).EnumerateArray().ToLookup(service => service.GetProperty("HandlerId").GetGuid());
        return
        [
            .. (await connections).EnumerateArray()
                .Select(connection => StatusOf(connection, serviceOf[connection.GetProperty("ConnectionId").GetGuid()].Cast<JsonElement?>().FirstOrDefault()))
                .OrderByDescending(NeedsAttention),
        ];
    }

    public static bool NeedsAttention(ConnectionStatus connection) =>
        connection.Health is "Unhealthy" or "Unreachable" || connection.FailuresInARow > 0;

    private static ConnectionStatus StatusOf(JsonElement connection, JsonElement? service)
    {
        JsonElement? stats = service is { } registered && registered.TryGetProperty("Stats", out var kept) ? kept : null;
        return new ConnectionStatus(
            connection.GetStringOrDefault("Name", ""),
            TextIn(connection, "Trigger"),
            TextIn(connection, "State"),
            connection.IsTrue("BindsService"),
            service is { } healthOf ? TextIn(healthOf, "HealthStatus") : null,
            service?.IsTrue("IsRunning"),
            service?.GetNullableInt("ConsecutiveFailures"),
            service?.GetNullableDateTime("LastContactTime"),
            stats?.GetProperty("RequestsForwarded").GetInt64(),
            stats?.GetProperty("ErrorCount").GetInt64(),
            stats?.GetProperty("AverageResponseMilliseconds").GetDouble());
    }

    private static string? TextIn(JsonElement element, string name) =>
        element.TryGetProperty(name, out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
}
