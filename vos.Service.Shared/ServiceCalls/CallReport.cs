namespace vos.Service.Shared.ServiceCalls;

// A failure or a stop is made only with its reason, because the broker refuses one without.
public sealed record CallReport
{
    public static CallReport Received { get; } = new("received", null);

    public static CallReport Completed { get; } = new("completed", null);

    public static CallReport Failed(string reason) => WithItsReason("failed", reason);

    public static CallReport Stopped(string reason) => WithItsReason("stopped", reason);

    private static CallReport WithItsReason(string word, string reason) =>
        string.IsNullOrWhiteSpace(reason)
            ? throw new ArgumentException($"A {word} call is reported with its reason.", nameof(reason))
            : new CallReport(word, reason);

    private CallReport(string word, string? reason)
    {
        Word = word;
        Reason = reason;
    }

    public string Word { get; }

    public string? Reason { get; }

    public bool FinishesTheCall => this != Received;
}
