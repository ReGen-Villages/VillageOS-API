namespace vos.Service.Shared;

public sealed record BrokerAnswer(
    bool Accepted, string? Refusal = null, bool CanBeTriedAgain = false, TimeSpan? Wait = null, bool HadNoRoom = false)
{
    public static readonly BrokerAnswer Done = new(true);
}
