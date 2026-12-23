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
        string? presentedTicket, string? sourceAddress, SubmissionTicket tickets, DeclaredRequestBudgets budgets) =>
        tickets.AddressMarkOf(presentedTicket) is { } mark
            ? (UnderItsBudget($"verified:{mark}", budgets.Verified), budgets.Verified)
            : ForSource(sourceAddress, budgets);

    // Every person using an assistant arrives from the assistant server's one address, so their requests are counted by handle.
    public static (string Key, RequestBudget Budget) ForHandle(AssistedSubmission held, DeclaredRequestBudgets budgets)
    {
        var budget = held.State == AssistedState.Verified ? budgets.Verified : budgets.Unverified;
        return (UnderItsBudget($"handle:{held.Handle}", budget), budget);
    }

    public static (string Key, RequestBudget Budget) ForSignIn(
        string? acceptedAccount, string? sourceAddress, DeclaredRequestBudgets budgets) =>
        acceptedAccount is null
            ? ForSource(sourceAddress, budgets)
            : (UnderItsBudget($"account:{acceptedAccount}", budgets.Verified), budgets.Verified);

    private static (string Key, RequestBudget Budget) ForSource(string? sourceAddress, DeclaredRequestBudgets budgets) =>
        (UnderItsBudget($"unverified:{sourceAddress ?? "unknown"}", budgets.Unverified), budgets.Unverified);

    private static string UnderItsBudget(string counted, RequestBudget budget) =>
        $"{counted}:{budget.RequestCount}/{(long)budget.Window.TotalSeconds}";
}
