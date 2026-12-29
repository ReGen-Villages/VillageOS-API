using System.Collections.Concurrent;
using vos.Service.Metabolism.Configuration;
using vos.Service.Metabolism.Helpers;
using vos.Service.Metabolism.Models;
using System.Globalization;
using vos.Service.Shared;

namespace vos.Service.Metabolism.Services;

public class Metabolism
{
    private static readonly TimeSpan LongestStep = TimeSpan.FromDays(1);

    private readonly ConcurrentDictionary<string, SimulationEntry> _simulations = new();
    private readonly MyceliumClient _myceliumClient;
    private readonly ILogger<Metabolism> _logger;
    private readonly ResourceDirection _direction;
    private readonly TimeProvider _time;
    private readonly object _updateLock = new();
    private int _registrationOrder;

    public Metabolism(MyceliumClient myceliumClient, ILogger<Metabolism> logger, ResourceDirection direction, TimeProvider? time = null)
    {
        _myceliumClient = myceliumClient;
        _logger = logger;
        _direction = direction;
        _time = time ?? TimeProvider.System;
    }

    // Raised when a relationship gains a simulation via a /handle request — the
    // subscription service adds it to what the subscription follows so its changes are streamed.
    public event Action<SimulationConfig>? RelationshipRegistered;

    // Raised when a simulation is cancelled — the subscription service stops following it.
    public event Action<SimulationConfig>? RelationshipCancelled;

    public SimulationEntry Register(SimulationConfig config, HeldModelToken token)
    {
        var entry = RegisterCore(config, token);
        RelationshipRegistered?.Invoke(config);
        return entry;
    }

    // Core registration without the membership announcement, so the internal restart from
    // UpdateProperty doesn't re-trigger an AddObjects on every property change.
    private SimulationEntry RegisterCore(SimulationConfig config, HeldModelToken token)
    {
        if (_simulations.TryRemove(config.RelationshipId, out var existing))
        {
            existing.Cts.Cancel();
            _logger.LogInformation("Cancelled previous simulation for {RelId}", config.RelationshipId);
        }

        var cts = new CancellationTokenSource();
        var order = Interlocked.Increment(ref _registrationOrder);
        var entry = new SimulationEntry
        {
            Config = config,
            Token = token,
            Cts = cts,
            RegisteredAt = DateTime.UtcNow,
            Status = "waiting"
        };

        entry.RunningTask = RunSimulationLoop(entry, order, cts.Token);
        _simulations[config.RelationshipId] = entry;
        return entry;
    }

    private async Task RunSimulationLoop(SimulationEntry entry, int order, CancellationToken ct)
    {
        try
        {
            await RunUntilEndTime(entry, order, ct);
        }
        catch (OperationCanceledException)
        {
            entry.Status = "cancelled";
            return;
        }
        catch (Exception ex)
        {
            entry.LastError = ex.Message;
            entry.Status = "failed";
            _logger.LogError(ex, "Simulation {RelId}: failed after {Ticks} ticks",
                entry.Config.RelationshipId, entry.TickCount);
            return;
        }

        entry.Status = "completed";
        _logger.LogInformation("Simulation {RelId}: completed after {Ticks} ticks",
            entry.Config.RelationshipId, entry.TickCount);
    }

    private async Task RunUntilEndTime(SimulationEntry entry, int order, CancellationToken ct)
    {
        var config = entry.Config;
        var verb = _direction.ProgressVerb;

        if (config.StartDelaySeconds > 0)
        {
            var delay = TimeSpan.FromSeconds((double)config.StartDelaySeconds);
            _logger.LogInformation("Simulation {RelId}: delaying {Seconds}s before start",
                config.RelationshipId, config.StartDelaySeconds);
            entry.Status = "delayed";
            await WaitAsync(delay, ct);
        }

        var waitTime = config.StartUtc - UtcNow;
        if (waitTime > TimeSpan.Zero)
        {
            entry.Status = "waiting";
            _logger.LogInformation("Simulation {RelId}: waiting {Seconds}s until start time",
                config.RelationshipId, waitTime.TotalSeconds);
            await WaitAsync(waitTime, ct);
        }
        else
        {
            // First ticks are staggered so simulations started together do not all write at once:
            // each waits (order * 200ms) plus a random amount before its first tick.
            var staggerMs = (order * 200) + Random.Shared.Next(0, 500);
            _logger.LogDebug("Simulation {RelId}: staggering initial tick by {Ms}ms", config.RelationshipId, staggerMs);
            await Task.Delay(TimeSpan.FromMilliseconds(staggerMs), _time, ct);
        }

        entry.Status = "active";
        _logger.LogInformation("Simulation {RelId}: active — {Verb} {Qty} {Unit} every {Freq}s on {Target}",
            config.RelationshipId, verb, config.Quantity, config.Unit, config.FrequencySeconds, config.TargetId);

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (UtcNow >= config.EndUtc)
                return;

            try
            {
                await entry.Token.ActAsync(() => TickAsync(entry), ct);
            }
            catch (Exception ex)
            {
                entry.LastError = ex.Message;
                _logger.LogWarning("Simulation {RelId} tick failed: {Error}", config.RelationshipId, ex.Message);
            }

            await WaitAsync(config.Interval, ct);
        }
    }

    // One Task.Delay takes no more than about 49 days.
    private async Task WaitAsync(TimeSpan duration, CancellationToken ct)
    {
        for (var left = duration; left > TimeSpan.Zero; left -= LongestStep)
            await Task.Delay(left < LongestStep ? left : LongestStep, _time, ct);
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    private async Task TickAsync(SimulationEntry entry)
    {
        var config = entry.Config;
        // Mycelium refuses an amount of zero, which is how a flow is paused.
        if (config.Quantity > 0m)
            await _myceliumClient.MoveQuantityAsync(config.TargetId, config.PropertyPath, config.RelationshipId, config.Quantity);
        entry.TickCount++;
        entry.LastTickUtc = DateTime.UtcNow;
        entry.LastError = null;
    }

    public virtual void UpdateProperty(string relationshipId, string propertyName, object? newValue)
    {
        // Lock so rapid sequential changes (such as quantity then frequencySeconds) don't race —
        // without this, both threads read the same old config and the first change is lost.
        lock (_updateLock)
        {
            if (!_simulations.TryGetValue(relationshipId, out var entry))
                return;

            var value = JsonValueUnwrapper.Unwrap(newValue);

            var old = entry.Config;
            SimulationConfig? updated = null;
            try
            {
                updated = propertyName switch
                {
                    "quantity" => old with { Quantity = Convert.ToDecimal(value, CultureInfo.InvariantCulture) },
                    "frequencySeconds" => old with { FrequencySeconds = Convert.ToDecimal(value, CultureInfo.InvariantCulture) },
                    "unit" => old with { Unit = value?.ToString() ?? "" },
                    "propertyPath" => old with { PropertyPath = value?.ToString() ?? "quantity" },
                    "startDelaySeconds" => old with { StartDelaySeconds = Convert.ToDecimal(value, CultureInfo.InvariantCulture) },
                    _ => null
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Failed to convert property {Prop}={Value}: {Error}", propertyName, value, ex.Message);
                return;
            }

            if (updated == null || updated == old) return; // a restart ticks at once, so a value already held must not cause one

            if (updated.Refusal is { } refusal)
            {
                _logger.LogWarning("Simulation {RelId}: {Refusal}; it keeps moving {Quantity} every {Freq}s",
                    relationshipId, refusal, old.Quantity, old.FrequencySeconds);
                return;
            }

            _logger.LogInformation("Simulation {RelId}: property {Prop} changed to {Value} — restarting",
                relationshipId, propertyName, value);
            RegisterCore(updated, entry.Token); // restart only; membership already covers this relationship
        }
    }

    public bool Cancel(string relationshipId)
    {
        if (_simulations.TryRemove(relationshipId, out var entry))
        {
            entry.Cts.Cancel();
            RelationshipCancelled?.Invoke(entry.Config);
            return true;
        }
        return false;
    }

    public virtual IEnumerable<SimulationEntry> GetAll() => _simulations.Values;

    public async Task StopAllAsync()
    {
        foreach (var entry in _simulations.Values)
            entry.Cts.Cancel();

        var tasks = _simulations.Values.Select(e => e.RunningTask).ToArray();
        if (tasks.Length > 0)
            await Task.WhenAll(tasks);

        _simulations.Clear();
    }
}

public class SimulationEntry
{
    public required SimulationConfig Config { get; init; }
    public required HeldModelToken Token { get; init; }
    public required CancellationTokenSource Cts { get; init; }
    public Task RunningTask { get; set; } = Task.CompletedTask;
    public DateTime RegisteredAt { get; init; }
    public int TickCount { get; set; }
    public DateTime? LastTickUtc { get; set; }
    public string Status { get; set; } = "waiting";
    public string? LastError { get; set; }
}
