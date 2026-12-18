namespace vos.Service.Intake;

// Counted apart from the request budget because each submission starts a discovery run that calls the outside sources.
public sealed class SubmissionsPerAddress(RequestBudgets budgets, TimeProvider clock)
{
    public TimeSpan? WaitBeforeAnother(string addressMark) => null;
}
