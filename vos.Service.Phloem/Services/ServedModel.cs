using System.Collections.Concurrent;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Shared;
using vos.Service.Shared.Hosting;

namespace vos.Service.Phloem.Services;

// Models share Thing identifiers, so what is read from one model is kept apart from every other model's.
public sealed class ServedModel(Guid modelId, BeginningGate beginnings, ModelClock? clock)
{
    private readonly CancellationTokenSource _ending = new();

    internal Guid ModelId { get; } = modelId;

    internal CancellationToken Ending => _ending.Token;
    internal bool HasEnded => _ending.IsCancellationRequested;

    internal BeginningGate Beginnings { get; set; } = beginnings;

    // Null for the launching model, which keeps the clock the service follows from its start.
    internal ModelClock? Clock { get; } = clock;
    internal ModelClockFollower? ClockFollower { get; set; }

    internal ConcurrentDictionary<Guid, Guid> BoundByRole { get; } = new();
    internal ConcurrentDictionary<string, Guid> ThingIdByName { get; } = new(StringComparer.Ordinal);

    internal HeldCadences Cadences { get; } = new();
    internal object FollowLock { get; } = new();
    internal Task? FollowingCadences { get; set; }

    internal Dictionary<Guid, string> ReportedCadences { get; } = new();
    internal (DateTimeOffset Model, DateTimeOffset Real)? LastCadenceLook { get; set; }

    internal WaitDeadlines Deadlines { get; } = new();
    internal WaitDeadlines RealTimeDeadlines { get; } = new();

    internal async Task EndAsync()
    {
        var stoppingTheClock = ClockFollower?.StopAsync(CancellationToken.None) ?? Task.CompletedTask;
        await _ending.CancelAsync();
        await stoppingTheClock;
    }
}
