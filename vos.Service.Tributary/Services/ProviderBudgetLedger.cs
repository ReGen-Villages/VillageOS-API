using System.Diagnostics;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Tributary.Services;

// Keyed by the budget's identifier, so every registration and model reaching one budget spends one count.
public sealed class ProviderBudgetLedger(string directory, TimeProvider clock)
{
    // A restart forgets a window this short, which costs the provider at most one window of calls.
    private static readonly TimeSpan LongestWindowNotKept = TimeSpan.FromMinutes(1);

    private sealed class Window
    {
        private long _copies;

        public List<Call> Calls { get; } = [];

        public KeptWindow CopyFor(Guid budgetId) => new(budgetId, ++_copies, [.. Calls.Select(call => call.End)]);
    }

    // An end still to come belongs to a call under way: it is when that call must have timed out.
    private sealed class Call(DateTimeOffset end)
    {
        public DateTimeOffset End { get; set; } = end;

        public DateTimeOffset EndIfAnsweredBy(DateTimeOffset now) => End < now ? End : now;
    }

    private sealed class Waiter(IReadOnlyList<ProviderBudget> budgets)
    {
        public IReadOnlyList<ProviderBudget> Budgets => budgets;
    }

    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Window> _windows = [];
    private readonly List<Waiter> _waiters = [];
    private readonly KeptWindowFiles _files = new(directory);
    private TaskCompletionSource _changed = NewChange();

    public async Task<BudgetTurn> TakeAsync(
        IReadOnlyList<ProviderBudget> budgets, TimeSpan callTimeout, TimeSpan mostWait, CancellationToken cancellationToken)
    {
        if (budgets.Count == 0) return BudgetTurn.WithoutABudget();

        var waiter = new Waiter(budgets);
        Join(waiter);
        try
        {
            var latestStart = clock.GetUtcNow() + mostWait;
            while (true)
            {
                Call? call = null;
                IReadOnlyList<KeptWindow> copies = [];
                TimeSpan wait;
                Task changed;
                lock (_lock)
                {
                    var now = clock.GetUtcNow();
                    var earliest = StartOf(waiter, now, counted => counted.EndIfAnsweredBy(now));
                    if (earliest <= now)
                        (call, copies) = Begin(waiter, now, callTimeout);
                    else if (earliest > latestStart)
                        return BudgetTurn.Refused(WholeSeconds(StartOf(waiter, now, counted => counted.End) - now));
                    wait = earliest - now;
                    changed = _changed.Task;
                }
                if (call is not null)
                {
                    Keep(copies);
                    return BudgetTurn.TakenUntil(() => End(budgets, call));
                }
                await WaitForAsync(changed, wait, cancellationToken);
            }
        }
        finally
        {
            Leave(waiter);
        }
    }

    private void Join(Waiter waiter)
    {
        var readBack = waiter.Budgets.Where(IsKept).Where(budget => !IsHeld(budget.Id))
            .ToDictionary(budget => budget.Id, budget => _files.Read(budget.Id));
        lock (_lock)
        {
            foreach (var budget in waiter.Budgets)
            {
                if (_windows.ContainsKey(budget.Id)) continue;
                var window = _windows[budget.Id] = new Window();
                if (readBack.TryGetValue(budget.Id, out var ends)) window.Calls.AddRange(ends.Select(end => new Call(end)));
            }
            _waiters.Add(waiter);
        }
    }

    private void Leave(Waiter waiter)
    {
        lock (_lock)
        {
            if (_waiters.Remove(waiter)) TellTheWaiters();
        }
    }

    // Replays the line in the order its calls asked, so none goes before one on the same budget that asked earlier.
    private DateTimeOffset StartOf(Waiter waiter, DateTimeOffset now, Func<Call, DateTimeOffset> endOf)
    {
        var ends = new Dictionary<Guid, List<DateTimeOffset>>();
        var lastStarts = new Dictionary<Guid, DateTimeOffset>();
        foreach (var next in _waiters)
        {
            var start = now;
            foreach (var budget in next.Budgets)
            {
                if (!ends.TryGetValue(budget.Id, out var counted))
                    ends[budget.Id] = counted = [.. _windows[budget.Id].Calls.Select(endOf)];
                start = Later(start, lastStarts.GetValueOrDefault(budget.Id));
                if (counted.Count >= budget.RequestCount)
                    start = Later(start, counted.OrderDescending().ElementAt(budget.RequestCount - 1) + budget.Window);
            }
            if (ReferenceEquals(next, waiter)) return start;

            foreach (var budget in next.Budgets)
            {
                ends[budget.Id].Add(start);
                lastStarts[budget.Id] = start;
            }
        }
        throw new UnreachableException("A call asks for its start only while it is in the line.");
    }

    private (Call Call, IReadOnlyList<KeptWindow> Copies) Begin(Waiter waiter, DateTimeOffset now, TimeSpan callTimeout)
    {
        var call = new Call(now + callTimeout);
        foreach (var budget in waiter.Budgets)
        {
            var calls = _windows[budget.Id].Calls;
            calls.RemoveAll(earlier => earlier.End <= now - budget.Window);
            calls.Add(call);
        }
        _waiters.Remove(waiter);
        return (call, CopiesOf(waiter.Budgets));
    }

    private void End(IReadOnlyList<ProviderBudget> budgets, Call call)
    {
        IReadOnlyList<KeptWindow> copies;
        lock (_lock)
        {
            call.End = clock.GetUtcNow();
            copies = CopiesOf(budgets);
            TellTheWaiters();
        }
        Keep(copies);
    }

    private void Keep(IReadOnlyList<KeptWindow> copies)
    {
        foreach (var copy in copies) _files.Write(copy);
    }

    private List<KeptWindow> CopiesOf(IReadOnlyList<ProviderBudget> budgets) =>
        [.. budgets.Where(IsKept).Select(budget => _windows[budget.Id].CopyFor(budget.Id))];

    private void TellTheWaiters()
    {
        if (_waiters.Count == 0) return;
        _changed.SetResult();
        _changed = NewChange();
    }

    private static TaskCompletionSource NewChange() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task WaitForAsync(Task changed, TimeSpan wait, CancellationToken cancellationToken)
    {
        using var stopTheTimer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await Task.WhenAny(changed, Task.Delay(wait, clock, stopTheTimer.Token));
        await stopTheTimer.CancelAsync();
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static DateTimeOffset Later(DateTimeOffset first, DateTimeOffset second) => first > second ? first : second;

    private static TimeSpan WholeSeconds(TimeSpan wait) => TimeSpan.FromSeconds(Math.Ceiling(wait.TotalSeconds));

    private static bool IsKept(ProviderBudget budget) => budget.Window > LongestWindowNotKept;

    private bool IsHeld(Guid budgetId)
    {
        lock (_lock) return _windows.ContainsKey(budgetId);
    }
}
