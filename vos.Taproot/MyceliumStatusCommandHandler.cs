using System.Text.Json;

namespace vos.Taproot;

public class MyceliumStatusCommandHandler
{
    private readonly TextWriter _writer;
    private readonly string _arg;
    private readonly MyceliumClient _mycelium;

    public MyceliumStatusCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
    {
        _arg = arg;
        _writer = writer;
        _mycelium = mycelium;
    }

    public async Task ExecuteAsync()
    {
        var tok = CommandWords.Split(_arg);
        if (tok.Length == 0) throw new CommandRefusedException(Usage);

        switch (tok[0])
        {
            case "status":
                await ShowSeedStatusAsync();
                break;
            case "endpoints":
                await ListEndpointsAsync();
                break;
            default:
                throw new CommandRefusedException(Usage);
        }
    }

    private async Task ShowSeedStatusAsync()
    {
        var status = await _mycelium.GetSeedStatusAsync();
        _writer.WriteLine(JsonSerializer.Serialize(status, new JsonSerializerOptions { WriteIndented = true }));
        if (PlatformStatusReads.StartUpIn(status).Ready)
            await ListConnectionsNeedingAttentionAsync();
    }

    private async Task ListConnectionsNeedingAttentionAsync()
    {
        var needing = (await PlatformStatusReads.ConnectionsAsync(_mycelium)).Where(PlatformStatusReads.NeedsAttention).ToList();
        _writer.WriteLine(needing.Count == 0 ? "No connection needs attention." : "Connections that need attention:");
        foreach (var connection in needing)
            _writer.WriteLine(
                $"  {connection.Name}: {connection.Health}, failures in a row: {connection.FailuresInARow}, "
                + $"last contact {connection.LastContact?.ToString("O") ?? "never"}");
    }

    private async Task ListEndpointsAsync()
    {
        var endpoints = await _mycelium.GetEndpointsAsync();
        if (endpoints.ValueKind != JsonValueKind.Array || endpoints.GetArrayLength() == 0)
        {
            _writer.WriteLine("No endpoint services registered.");
            return;
        }

        _writer.WriteLine("Endpoint services:");
        foreach (var ep in endpoints.EnumerateArray())
        {
            var subdomain = ep.GetStringOrDefault("Subdomain", "unknown");
            var connection = ep.GetStringOrDefault("Name", "unknown");
            var port = ep.GetStringOrDefault("ServicePort", "unknown");
            _writer.WriteLine($"  {subdomain} → {connection}, port {port}");
        }
    }

    private const string Usage = """
        Usage:
          mycelium status             - Show seed loading status, and each connection that needs attention
          mycelium endpoints          - List registered endpoint services
        """;
}
