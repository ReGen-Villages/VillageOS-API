namespace vos.Service.Tributary.Services;

// Calls to a provider that go on after the visit that started them has been answered. What a call came to is held
// here only when the disk does not have it, until a visit takes it.
public sealed class RunningCalls<TAnswer>(TimeProvider clock) where TAnswer : class
{
    private static readonly TimeSpan LongestHeld = TimeSpan.FromMinutes(10);

    public readonly record struct Ended(TAnswer Answer, bool IsOnDisk);

    private sealed class Call
    {
        public TaskCompletionSource<TAnswer> Outcome { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public DateTimeOffset? EndedAt { get; set; }
    }

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Call> _calls = [];

    /// <summary>Null when the call is still under way at the end of the visit.</summary>
    public async Task<TAnswer?> VisitAsync(
        string key, Func<Task<Ended>> start, TimeSpan longestVisit, CancellationToken cancellationToken)
    {
        using var stopTheTimer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var visitEnds = Task.Delay(longestVisit, clock, stopTheTimer.Token);

        var (call, isNew) = Join(key);
        if (isNew) _ = Task.Run(() => RunAsync(key, call, start), CancellationToken.None);

        await Task.WhenAny(call.Outcome.Task, visitEnds);
        await stopTheTimer.CancelAsync();
        if (!call.Outcome.Task.IsCompleted) return null;

        Forget(key, call);
        return await call.Outcome.Task;
    }

    private (Call Call, bool IsNew) Join(string key)
    {
        lock (_lock)
        {
            var now = clock.GetUtcNow();
            foreach (var (held, _) in _calls.Where(entry => now - entry.Value.EndedAt > LongestHeld).ToList())
                _calls.Remove(held);

            if (_calls.TryGetValue(key, out var underWay)) return (underWay, false);
            return (_calls[key] = new Call(), true);
        }
    }

    private async Task RunAsync(string key, Call call, Func<Task<Ended>> start)
    {
        try
        {
            var ended = await start();
            if (ended.IsOnDisk) Forget(key, call);
            else MarkEnded(call);
            call.Outcome.SetResult(ended.Answer);
        }
        catch (Exception exception)
        {
            MarkEnded(call);
            call.Outcome.SetException(exception);
        }
    }

    private void MarkEnded(Call call)
    {
        lock (_lock) call.EndedAt = clock.GetUtcNow();
    }

    private void Forget(string key, Call call)
    {
        lock (_lock)
        {
            if (_calls.TryGetValue(key, out var held) && ReferenceEquals(held, call)) _calls.Remove(key);
        }
    }
}
