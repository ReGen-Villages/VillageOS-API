using System.Text.Json;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Service.Shared.Hosting;

namespace vos.Service.Phloem.Execution;

public sealed class CadenceKeeper : BackgroundService
{
    private static readonly TimeSpan BetweenLooks = TimeSpan.FromSeconds(1);

    private readonly IMyceliumGateway _gateway;
    private readonly PipelineStarter _starter;
    private readonly PipelineExecutor _executor;
    private readonly ModelClock _launchClock;
    private readonly TimeProvider _real;
    private readonly ILogger<CadenceKeeper> _logger;
    private readonly ServedModels _served;

    public CadenceKeeper(IMyceliumGateway gateway, PipelineStarter starter, PipelineExecutor executor, ModelClock clock,
        ILogger<CadenceKeeper> logger, TimeProvider? real = null, ServedModels? served = null)
    {
        _gateway = gateway;
        _starter = starter;
        _executor = executor;
        _launchClock = clock;
        _logger = logger;
        _real = real ?? TimeProvider.System;
        _served = served ?? new ServedModels(new ModelTokens());
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failuresInARow = 0;
        try
        {
            while (true)
            {
                await Task.Delay(WaitBeforeLook(failuresInARow), _real, stoppingToken);
                failuresInARow = await LookReportingFailuresAsync(failuresInARow, stoppingToken);
            }
        }
        catch (OperationCanceledException) { }
    }

    // Answers how many looks in a row have failed, saying so only when the first fails and when one works again.
    public async Task<int> LookReportingFailuresAsync(int failuresInARow, CancellationToken cancellationToken)
    {
        try
        {
            await LookAsync(cancellationToken);
            if (failuresInARow > 0) _logger.LogInformation("Looking at the cadences works again");
            return 0;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            if (failuresInARow == 0) _logger.LogWarning(ex, "Looking at the cadences failed; looking again less often until it works");
            return failuresInARow + 1;
        }
    }

    // A broker that cannot be reached, or that refuses this orchestrator's key, is asked less often the longer it
    // keeps failing, so the key exchange it rate-limits for every service on the machine is not spent here.
    public static TimeSpan WaitBeforeLook(int failuresInARow) =>
        failuresInARow == 0 ? BetweenLooks : TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, Math.Min(failuresInARow, 6))));

    // This clock learns a change of the broker's as it is announced, or after ModelClockReconnectDelay while its
    // stream was down, so a change of speed can reach it that late and move it ahead in one step. The window allows
    // twice the model time the clock's speed covers in that delay and the time since the last look; anything earlier
    // was jumped over. The first look covers nothing behind it.
    public async Task<IReadOnlyList<Task<PipelineRunResult>>> LookAsync(CancellationToken cancellationToken)
    {
        var runs = new List<Task<PipelineRunResult>>();
        await _served.ForEachAsync(() => LookInTheModelInHandAsync(runs, cancellationToken));
        return runs;
    }

    private async Task LookInTheModelInHandAsync(List<Task<PipelineRunResult>> runs, CancellationToken cancellationToken)
    {
        var model = _served.OfTheWorkInHand();
        var clock = _served.ClockOfTheWorkInHand(_launchClock);
        var now = clock.GetUtcNow();
        var realNow = _real.GetUtcNow();
        var coveredFrom = model.LastCadenceLook is { } last
            ? Later(last.Model, now - 2 * (realNow - last.Real + ServiceHost.ModelClockReconnectDelay) * clock.Rate)
            : now;
        model.LastCadenceLook = (now, realNow);

        foreach (var cadence in await _gateway.CadencesAsync(cancellationToken))
        {
            var due = CadenceSchedule.DueAt(cadence, now, coveredFrom);
            if (due.Count == 0) continue;

            // Written before any run starts, so a failure in between loses a run rather than starting it twice.
            try
            {
                await _gateway.SetLastDueAsync(cadence.Id, due[^1], cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                ReportUnlessAlreadySaid(model, cadence, ex, "Cadence '{Cadence}' could not be marked due, so nothing is started from it");
                continue;
            }

            var start = await _starter.ResolveAsync(cadence.Id, null, null, cancellationToken);
            if (!start.Started)
            {
                ReportUnlessAlreadySaid(model, cadence, null, "Cadence '{Cadence}' starts nothing: " + start.Refusal);
                continue;
            }
            if (model.ReportedCadences.Remove(cadence.Id)) _logger.LogInformation("Cadence '{Cadence}' starts runs again", cadence.Name);
            var subject = new RunSubject(cadence.Id, cadence.Name);
            foreach (var instant in due)
            {
                var parameters = JsonSerializer.SerializeToElement(new Dictionary<string, string> { [ModelNames.Due] = instant.ToString("o") });
                runs.Add(Task.Run(() => _executor.RunAsync(start.PipelineId!.Value, parameters, CancellationToken.None, subject: subject)));
            }
        }
    }

    private static DateTimeOffset Later(DateTimeOffset first, DateTimeOffset second) => first > second ? first : second;

    // Looked at every second, so a cadence is reported when what is wrong with it changes, not on every look.
    private void ReportUnlessAlreadySaid(ServedModel model, Cadence cadence, Exception? failure, string message)
    {
        if (model.ReportedCadences.TryGetValue(cadence.Id, out var said) && said == message) return;
        model.ReportedCadences[cadence.Id] = message;
        _logger.LogWarning(failure, message, cadence.Name);
    }
}
