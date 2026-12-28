namespace vos.Service.Tributary.Services;

// Held while the call is under way, and disposed once the provider has answered or the call is given up on.
public sealed class BudgetTurn : IDisposable
{
    private Action? _giveBack;

    private BudgetTurn(bool taken, TimeSpan tryAgainAfter, Action? giveBack)
    {
        Taken = taken;
        TryAgainAfter = tryAgainAfter;
        _giveBack = giveBack;
    }

    public static BudgetTurn WithoutABudget() => new(true, TimeSpan.Zero, null);

    public static BudgetTurn TakenUntil(Action giveBack) => new(true, TimeSpan.Zero, giveBack);

    public static BudgetTurn Refused(TimeSpan tryAgainAfter) => new(false, tryAgainAfter, null);

    public bool Taken { get; }

    public TimeSpan TryAgainAfter { get; }

    public void Dispose() => Interlocked.Exchange(ref _giveBack, null)?.Invoke();
}
