using vos.Service.Shared.Subscriptions;

namespace vos.Service.Tributary.Services;

// Keyed by the budget's identifier, so every registration and model reaching one budget spends one count.
public sealed class ProviderBudgetLedger(string directory, TimeProvider clock)
{
    // A restart forgets a window this short, which costs the provider at most one window of calls.
    private static readonly TimeSpan LongestWindowNotKept = TimeSpan.FromMinutes(1);

    private sealed class Window
    {
        public List<DateTimeOffset> Times { get; } = [];
        public long Version { get; set; }
    }

    private sealed record Reservation(BudgetTurn Turn, DateTimeOffset At, IReadOnlyList<KeptWindow> Copies);

    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Window> _windows = [];
    private readonly KeptWindowFiles _files = new(directory);

    public async Task<BudgetTurn> TakeAsync(
        IReadOnlyList<ProviderBudget> budgets, TimeSpan callTimeout, TimeSpan mostWait, CancellationToken cancellationToken)
    {
        if (budgets.Count == 0) return new BudgetTurn(true, TimeSpan.Zero);

        var reservation = Reserve(budgets, mostWait);
        if (!reservation.Turn.Taken) return reservation.Turn;
        Keep(reservation.Copies);

        var wait = reservation.At - clock.GetUtcNow();
        if (wait <= TimeSpan.Zero) return reservation.Turn;
        try
        {
            await Task.Delay(wait, clock, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Keep(GiveBack(budgets, reservation.At));
            throw;
        }
        return reservation.Turn;
    }

    private Reservation Reserve(IReadOnlyList<ProviderBudget> budgets, TimeSpan mostWait)
    {
        var readBack = budgets.Where(IsKept).Where(budget => !IsHeld(budget.Id)).DistinctBy(budget => budget.Id)
            .ToDictionary(budget => budget.Id, budget => _files.Read(budget.Id));

        lock (_lock)
        {
            var now = clock.GetUtcNow();
            var at = now;
            foreach (var budget in budgets)
            {
                var window = WindowOf(budget.Id, readBack);
                window.Times.RemoveAll(time => time <= now - budget.WindowWithMargin);
                if (EarliestSlot(window, budget) is var slot && slot > at) at = slot;
            }

            if (at - now > mostWait)
                return new Reservation(new BudgetTurn(false, WholeSeconds(at - now)), at, []);

            foreach (var budget in budgets)
            {
                var window = _windows[budget.Id];
                window.Times.Add(at);
                window.Version++;
            }
            return new Reservation(new BudgetTurn(true, TimeSpan.Zero), at, CopiesOf(budgets));
        }
    }

    private void Keep(IReadOnlyList<KeptWindow> copies)
    {
        foreach (var copy in copies) _files.Write(copy);
    }

    private IReadOnlyList<KeptWindow> GiveBack(IReadOnlyList<ProviderBudget> budgets, DateTimeOffset at)
    {
        lock (_lock)
        {
            foreach (var budget in budgets)
            {
                var window = _windows[budget.Id];
                window.Times.Remove(at);
                window.Version++;
            }
            return CopiesOf(budgets);
        }
    }

    private List<KeptWindow> CopiesOf(IReadOnlyList<ProviderBudget> budgets) =>
        [.. budgets.Where(IsKept).Select(budget => new KeptWindow(budget.Id, _windows[budget.Id].Version, [.. _windows[budget.Id].Times]))];

    // Never before a slot already handed out, so a window's times stay in order and its count-th newest is the one to leave.
    private static DateTimeOffset EarliestSlot(Window window, ProviderBudget budget)
    {
        var times = window.Times;
        if (times.Count == 0) return DateTimeOffset.MinValue;
        var afterTheLast = times[^1];
        return times.Count < budget.RequestCount ? afterTheLast : Later(afterTheLast, times[^budget.RequestCount] + budget.WindowWithMargin);
    }

    private static DateTimeOffset Later(DateTimeOffset first, DateTimeOffset second) => first > second ? first : second;

    private static TimeSpan WholeSeconds(TimeSpan wait) => TimeSpan.FromSeconds(Math.Ceiling(wait.TotalSeconds));

    private static bool IsKept(ProviderBudget budget) => budget.Window > LongestWindowNotKept;

    private bool IsHeld(Guid budgetId)
    {
        lock (_lock) return _windows.ContainsKey(budgetId);
    }

    private Window WindowOf(Guid budgetId, IReadOnlyDictionary<Guid, IReadOnlyList<DateTimeOffset>> readBack)
    {
        if (_windows.TryGetValue(budgetId, out var window)) return window;
        window = new Window();
        if (readBack.TryGetValue(budgetId, out var times)) window.Times.AddRange(times);
        _windows[budgetId] = window;
        return window;
    }
}
