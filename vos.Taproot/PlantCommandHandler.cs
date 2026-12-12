using System.Text.Json;

namespace vos.Taproot;

public class PlantCommandHandler
{
    private readonly TextWriter _writer;
    private readonly string _arg;
    private readonly MyceliumClient _mycelium;

    public PlantCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
    {
        _arg = arg;
        _writer = writer;
        _mycelium = mycelium;
    }

    public async Task ExecuteAsync()
    {
        var (filePath, mode, ringBufferSize, sampleRate, sampleSeconds) = ParseArguments();

        if (string.IsNullOrEmpty(filePath))
            throw new CommandRefusedException(Usage);

        await PlantSeedAsync(filePath, mode, ringBufferSize, sampleRate, sampleSeconds);
    }

    private async Task PlantSeedAsync(string filePath, string? mode, int? ringBufferSize, int? sampleRate, int? sampleSeconds)
    {
        if (!Path.HasExtension(filePath))
            filePath += ".json";

        if (!File.Exists(filePath))
            throw new CommandRefusedException($"File not found: {filePath}");

        var modelJson = await File.ReadAllTextAsync(filePath);
        await _mycelium.SetModelAsync(modelJson);
        _writer.WriteLine($"Model loaded from {filePath}");

        if (string.IsNullOrEmpty(mode))
            return;

        await SetAllPropertyModesAsync(mode, ringBufferSize, sampleRate, sampleSeconds);
    }

    private async Task SetAllPropertyModesAsync(string mode, int? ringBufferSize, int? sampleRate, int? sampleSeconds)
    {
        _writer.WriteLine($"Setting all properties to {mode} mode...");

        var things = await _mycelium.GetAllThingsAsync();
        var propertyCount = 0;
        var thingCount = 0;
        var notSet = new List<string>();

        foreach (var thing in things.EnumerateArray())
        {
            if (!thing.TryGetProperty("Id", out var idProp))
                continue;

            var thingId = Guid.Parse(idProp.GetString()!);
            var thingName = thing.GetStringOrDefault("Name", "");
            var thingPropertyCount = 0;

            if (thing.TryGetProperty("Properties", out var props) && props.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in props.EnumerateObject())
                {
                    try
                    {
                        await _mycelium.SetPropertyModeAsync(thingId, prop.Name, mode, ringBufferSize, sampleRate, sampleSeconds);
                        propertyCount++;
                        thingPropertyCount++;
                    }
                    catch (Exception ex)
                    {
                        _writer.WriteLine($"  Warning: Could not set mode for {thingName}.{prop.Name}: {OperatorMessage.For(ex)}");
                        notSet.Add($"{thingName}.{prop.Name}");
                    }
                }
            }

            if (thingPropertyCount > 0)
                thingCount++;
        }

        _writer.WriteLine($"Configured {propertyCount} properties across {thingCount} things to {mode} mode");

        if (mode.Equals("ringbuffer", StringComparison.OrdinalIgnoreCase) && ringBufferSize.HasValue)
            _writer.WriteLine($"  Ring buffer size: {ringBufferSize}");
        else if (mode.Equals("sampledbyobservations", StringComparison.OrdinalIgnoreCase) && sampleRate.HasValue)
            _writer.WriteLine($"  Sample rate: 1 in {sampleRate}");
        else if (mode.Equals("sampledbytime", StringComparison.OrdinalIgnoreCase) && sampleSeconds.HasValue)
            _writer.WriteLine($"  Sample seconds: {sampleSeconds}");

        if (notSet.Count > 0)
            throw new CommandRefusedException($"The mode was not set for {string.Join(", ", notSet)}.");
    }

    private (string? filePath, string? mode, int? ringBufferSize, int? sampleRate, int? sampleSeconds) ParseArguments()
    {
        var tokens = _arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        string? filePath = null;
        string? mode = null;
        int? ringBufferSize = null;
        int? sampleRate = null;
        int? sampleSeconds = null;

        foreach (var token in tokens)
        {
            if (CommandOptions.TryNumber(token, "--ringbuffer", out var rbSize))
            {
                ringBufferSize = rbSize;
            }
            else if (CommandOptions.TryNumber(token, "--samplerate", out var sr))
            {
                sampleRate = sr;
            }
            else if (CommandOptions.TryNumber(token, "--sampleseconds", out var seconds))
            {
                sampleSeconds = seconds;
            }
            else if (filePath == null)
            {
                filePath = token;
            }
            // The second positional word is the mode, whatever it says: the platform decides.
            else if (mode == null)
            {
                mode = token;
            }
        }

        return (filePath, mode, ringBufferSize, sampleRate, sampleSeconds);
    }

    private const string Usage = """
        Usage: plant <file> [mode] [options]

        Arguments:
          <file>              Path to the seed JSON file
          [mode]              Optional temporal mode for all properties.
                              Run 'config mode' to see the modes this platform accepts.

        Options:
          --ringbuffer=N      Ring buffer size (for RingBuffer mode, default: 100)
          --samplerate=N      Keep 1 in N readings (for SampledByObservations mode, default: 100)
          --sampleseconds=N   Keep the newest reading in each N seconds (for SampledByTime mode, default: 60)

        Examples:
          plant mymodel.json                         Load seed with default mode
          plant mymodel.json FullHistory             Load and enable full history
          plant mymodel.json RingBuffer --ringbuffer=50   Load with ring buffer of 50
        """;
}
