using System.Globalization;
using System.Text.Json;
using vos.Service.Metabolism.Models;
using vos.Service.Shared;

namespace vos.Service.Metabolism.Services;

public class HandleRequestProcessor
{
    private readonly Metabolism _engine;
    private readonly ILogger<HandleRequestProcessor> _logger;

    public HandleRequestProcessor(Metabolism engine, ILogger<HandleRequestProcessor> logger)
    {
        _engine = engine;
        _logger = logger;
    }

    public (SimulationEntry? entry, string? error) ProcessHandle(HandleRequest request, HeldModelToken token)
    {
        if (string.IsNullOrEmpty(request.SubjectId) || string.IsNullOrEmpty(request.TargetId))
            return (null, "Missing required fields: subjectId and targetId are required");

        SimulationConfig config;
        try
        {
            config = ExtractConfig(request);
        }
        catch (FormatException unreadable)
        {
            return (null, unreadable.Message);
        }

        if (config.Refusal is { } refusal)
            return (null, refusal);

        var entry = _engine.Register(config, token);

        _logger.LogInformation("Registered simulation for {RelId}: {Quantity} {Unit} every {Freq}s",
            config.RelationshipId, config.Quantity, config.Unit, config.FrequencySeconds);

        return (entry, null);
    }

    internal static SimulationConfig ExtractConfig(HandleRequest request)
    {
        decimal quantity = 1.0m;
        string propertyPath = "quantity";
        string unit = "";
        decimal frequencySeconds = 60m;
        var startUtc = DateTime.UtcNow;
        var endUtc = new DateTime(2099, 12, 31, 23, 59, 59, DateTimeKind.Utc);
        decimal startDelaySeconds = 0m;

        if (request.Properties.HasValue && request.Properties.Value.ValueKind == JsonValueKind.Object)
        {
            var props = request.Properties.Value;

            if (props.TryGetProperty("quantity", out var quantityProp) && quantityProp.ValueKind == JsonValueKind.Number)
                quantity = quantityProp.GetDecimal();

            if (props.TryGetProperty("propertyPath", out var pathProp) && pathProp.ValueKind == JsonValueKind.String)
                propertyPath = pathProp.GetString() ?? "quantity";

            if (props.TryGetProperty("unit", out var unitProp) && unitProp.ValueKind == JsonValueKind.String)
                unit = unitProp.GetString() ?? "";

            if (props.TryGetProperty("frequencySeconds", out var freqProp) && freqProp.ValueKind == JsonValueKind.Number)
                frequencySeconds = freqProp.GetDecimal();

            if (props.TryGetProperty("startUtc", out var startProp) && startProp.ValueKind == JsonValueKind.String)
                startUtc = ReadUtc("startUtc", startProp.GetString()!);

            if (props.TryGetProperty("endUtc", out var endProp) && endProp.ValueKind == JsonValueKind.String)
                endUtc = ReadUtc("endUtc", endProp.GetString()!);

            if (props.TryGetProperty("startDelaySeconds", out var delayProp) && delayProp.ValueKind == JsonValueKind.Number)
                startDelaySeconds = delayProp.GetDecimal();
        }

        return new SimulationConfig(
            request.RelationshipId!, request.SubjectId, request.TargetId,
            quantity, unit, propertyPath, frequencySeconds, startUtc, endUtc, startDelaySeconds);
    }

    private static DateTime ReadUtc(string property, string asWritten) =>
        DateTime.TryParse(asWritten, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : throw new FormatException($"{property} must be a date, such as 2027-03-01T10:00:00Z; it was \"{asWritten}\"");
}
