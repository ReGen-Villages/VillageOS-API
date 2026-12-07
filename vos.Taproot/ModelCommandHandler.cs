using System.Text.Json;

namespace vos.Taproot;

public class ModelCommandHandler
{
    private readonly TextWriter _writer;
    private readonly string _arg;
    private readonly MyceliumClient _mycelium;

    public ModelCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
    {
        _arg = arg;
        _writer = writer;
        _mycelium = mycelium;
    }

    public async Task ExecuteAsync()
    {
        var tok = _arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length == 0) throw new CommandRefusedException(Usage);

        switch (tok[0])
        {
            case "list":
                await ListModelsAsync();
                break;
            case "switch" when tok.Length >= 2:
                await SwitchModelAsync(tok[1]);
                break;
            default:
                throw new CommandRefusedException(Usage);
        }
    }

    private async Task ListModelsAsync()
    {
        var models = await _mycelium.ListModelsAsync();
        if (models.ValueKind != JsonValueKind.Array || models.GetArrayLength() == 0)
        {
            _writer.WriteLine("No models found.");
            return;
        }

        _writer.WriteLine("Available models:");
        foreach (var model in models.EnumerateArray())
        {
            var id = model.GetStringOrDefault("Id", "unknown");
            var name = model.GetStringOrDefault("Name", "unknown");
            _writer.WriteLine($"  {name} ({id})");
        }
    }

    private async Task SwitchModelAsync(string modelIdOrName)
    {
        if (!Guid.TryParse(modelIdOrName, out var modelId))
        {
            var models = await _mycelium.ListModelsAsync();
            var match = FindModelByName(models, modelIdOrName);
            modelId = match ?? throw new CommandRefusedException($"Model not found: {modelIdOrName}");
        }

        await _mycelium.SwitchModelAsync(modelId);
        _writer.WriteLine($"Switched to model {modelId}.");
    }

    private static Guid? FindModelByName(JsonElement models, string name)
    {
        if (models.ValueKind != JsonValueKind.Array) return null;
        foreach (var model in models.EnumerateArray())
        {
            var n = model.GetStringOrDefault("Name", "");
            if (n.Equals(name, StringComparison.OrdinalIgnoreCase)
                && Guid.TryParse(model.GetStringOrDefault("Id", ""), out var id))
                return id;
        }
        return null;
    }

    private const string Usage = """
        Usage:
          model list                - List available models
          model switch <id|name>    - Switch to a different model
        """;
}
