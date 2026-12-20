namespace vos.Service.Tributary.Services;

// Held while the call is under way, and disposed once the provider has answered or the call is given up on.
public sealed class BudgetTurn(bool taken, TimeSpan tryAgainAfter) : IDisposable
{
    public bool Taken { get; } = taken;

    public TimeSpan TryAgainAfter { get; } = tryAgainAfter;

    public void Dispose()
    {
    }
}
