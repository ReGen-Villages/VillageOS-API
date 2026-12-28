namespace vos.Service.Metabolism.Models;

public record SimulationConfig(
    string RelationshipId,
    string SubjectId,
    string TargetId,
    string SubjectName,
    decimal Quantity,
    string Unit,
    string PropertyPath,
    decimal FrequencySeconds,
    DateTime StartUtc,
    DateTime EndUtc,
    decimal StartDelaySeconds = 0m
)
{
    // Each tick is a write, so this holds a simulation to one write a second.
    public const decimal ShortestFrequencySeconds = 1m;

    public TimeSpan Interval => TimeSpan.FromSeconds((double)FrequencySeconds);

    public string? Refusal =>
        FrequencySeconds < ShortestFrequencySeconds
            ? $"frequencySeconds must be at least {ShortestFrequencySeconds} second; it was {FrequencySeconds}"
        : Quantity < 0m
            ? $"quantity must be zero or more; it was {Quantity}"
        : null;
}
