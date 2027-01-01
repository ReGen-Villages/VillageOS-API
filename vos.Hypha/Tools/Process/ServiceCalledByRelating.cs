using System.Text.Json.Nodes;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Process;

public sealed record ServiceCalledByRelating(NamedThing Connection, NamedThing? Service)
{
    private const int SelectionReadsAtMost = 4;

    public static async Task<ServiceCalledByRelating?> OfAsync(MyceliumClient mycelium, Guid predicate)
    {
        var selection = (await mycelium.ReadSelectionAsync(ServiceCalls.FirstSelector(predicate))).GetProperty("snapshot");
        if (!ServiceCalls.NamesAConnection(predicate, selection)) return null;

        for (var reads = 1; reads < SelectionReadsAtMost; reads++)
        {
            var missing = ServiceCalls.NamedButNotCarried(Guid.Empty, selection);
            if (ServiceCalls.CalledByRelating(predicate, selection) is { Service: { } service } called
                && !missing.Contains(called.Connection.Id) && !missing.Contains(service.Id)) return called;

            if (missing.Count == 0) break;
            selection = ServiceCalls.Together(
                selection, (await mycelium.ReadSelectionAsync(ServiceCalls.SelectorOf(missing))).GetProperty("snapshot"));
        }
        return ServiceCalls.CalledByRelating(predicate, selection);
    }

    public JsonObject Shown() => new() { ["connection"] = Connection.Name, ["service"] = Service?.Name };
}
