using System.ComponentModel;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.PlatformClient;

namespace vos.Hypha.Tests.Https;

public sealed class ToolsForTwoPeople(MyceliumClient mycelium, ILogger<ActivityReport> reportLogger)
{
    public const string ThingPath = "/api/things/00000000-0000-4000-9000-0000000000a1";

    [McpServerTool(Name = "read_a_thing", ReadOnly = true)]
    [Description("Reads one Thing.")]
    [RequiresPolicy(MyceliumPolicy.ReadModel)]
    public async Task<string> ReadAsync() =>
        (await mycelium.GetThingAsync(HttpsServerUnderTest.Thing))?.GetRawText() ?? "not found";

    [McpServerTool(Name = "rename_a_thing", Idempotent = true)]
    [Description("Renames one Thing and reports the change.")]
    [RequiresPolicy(MyceliumPolicy.EditorOrAdmin)]
    public async Task<string> RenameAsync(string name)
    {
        await mycelium.RenameThingAsync(HttpsServerUnderTest.Thing, name);
        await new ActivityReport(mycelium, reportLogger).ReportAsync($"Renamed a Thing to {name}");
        return "renamed";
    }
}
