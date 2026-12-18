namespace vos.Service.Intake;

// Counted apart from the request budget because each submission starts a discovery run that calls the outside sources.
public sealed class SubmissionsPerAddress(RequestBudgets budgets, TimeProvider clock)
{
    private readonly Dictionary<string, Window> _windows = [];

    public TimeSpan? WaitBeforeAnother(string addressMark)
    {
        var budget = budgets.Current.Submissions;
        var now = clock.GetUtcNow();
        lock (_windows)
        {
            foreach (var passed in _windows.Where(entry => entry.Value.Opened + budget.Window <= now).Select(entry => entry.Key).ToList())
                _windows.Remove(passed);

            if (!_windows.TryGetValue(addressMark, out var window))
            {
                _windows[addressMark] = new Window(now, 1);
                return null;
            }

            if (window.Count >= budget.RequestCount)
                return window.Opened + budget.Window - now;

            _windows[addressMark] = window with { Count = window.Count + 1 };
            return null;
        }
    }

    private sealed record Window(DateTimeOffset Opened, int Count);
}
