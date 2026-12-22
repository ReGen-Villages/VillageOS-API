namespace vos.Service.Intake;

public sealed record RequestBudget(int RequestCount, TimeSpan Window)
{
    // Shared by everybody behind one forwarded address, so it sits far above what filling a form in costs.
    public static readonly RequestBudget Fallback = new(20, TimeSpan.FromSeconds(600));
}

public sealed record DeclaredRequestBudgets(
    RequestBudget Verified, RequestBudget Unverified, RequestBudget Submissions, IReadOnlyList<string> FallbackReasons)
{
    public static readonly DeclaredRequestBudgets Fallback = new(RequestBudget.Fallback, RequestBudget.Fallback, RequestBudget.Fallback, []);
}

public sealed class RequestBudgets
{
    private DeclaredRequestBudgets _current = DeclaredRequestBudgets.Fallback;

    public DeclaredRequestBudgets Current => Volatile.Read(ref _current);

    public void Replace(DeclaredRequestBudgets budgets) => Volatile.Write(ref _current, budgets);
}

public static class RequestPartition
{
    public static (string Key, RequestBudget Budget) For(
        string? presentedTicket, string? sourceAddress, SubmissionTicket tickets, DeclaredRequestBudgets budgets)
    {
        var (counted, budget) = tickets.AddressMarkOf(presentedTicket) is { } mark
            ? ($"verified:{mark}", budgets.Verified)
            : ($"unverified:{sourceAddress ?? "unknown"}", budgets.Unverified);
        return (UnderItsBudget(counted, budget), budget);
    }

    // Every person using an assistant arrives from the assistant server's one address, so their requests are counted by handle.
    public static (string Key, RequestBudget Budget) ForHandle(AssistedSubmission held, DeclaredRequestBudgets budgets)
    {
        var budget = held.State == AssistedState.Verified ? budgets.Verified : budgets.Unverified;
        return (UnderItsBudget($"handle:{held.Handle}", budget), budget);
    }

    private static string UnderItsBudget(string counted, RequestBudget budget) =>
        $"{counted}:{budget.RequestCount}/{(long)budget.Window.TotalSeconds}";
}
