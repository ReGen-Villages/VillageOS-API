using System.Net;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Service.Shared.Hosting;

namespace vos.Service.Phloem.Execution;

public sealed class StartUpSequence(
    MyceliumGateway gateway, PipelineExecutor executor, BeginningGate beginnings, ILogger<StartUpSequence> logger, int port,
    Func<TimeSpan, CancellationToken, Task>? pause = null)
{
    private readonly Func<TimeSpan, CancellationToken, Task> _pause = pause ?? Task.Delay;


    public Task RunAsync(CancellationToken stopping) => RecoverAsync(beginnings, registers: true, tokenOfItsModel: null, stopping);

    public void ServeEachModelHandedOver(ModelTokens tokens, ServedModels served, CancellationToken stopping) =>
        tokens.ModelHeld += handedOver =>
        {
            var model = served.HandedOver(handedOver.ModelId);
            var itsBeginnings = model.Beginnings;
            FollowTheClockOf(model, served, stopping);
            // A dropped model holds no token, and the service's own credential would write its run to another model.
            _ = Task.Run(() => MyceliumModelToken.ActingForAsync(handedOver.Token,
                () => RecoverAsync(itsBeginnings, registers: false,
                    () => tokens.For(handedOver.ModelId) ?? handedOver.Token, stopping)));
        };

    private void FollowTheClockOf(ServedModel model, ServedModels served, CancellationToken stopping)
    {
        if (model.Clock is not { } clock || model.ClockFollower is not null) return;

        var follower = new ModelClockFollower(clock, gateway.ListenForModelClockAsync, logger, "Phloem",
            ServiceHost.ModelClockReconnectDelay, () => served.HeldTokenOf(model));
        model.ClockFollower = follower;
        _ = follower.StartAsync(stopping);
        stopping.Register(() => _ = follower.StopAsync(CancellationToken.None));
    }

    // The listing comes before the registration, so no run this orchestrator begins is in it; the recovery still waits
    // for the registration so it writes to a broker that is ready, and a refusal for good is logged by the gateway.
    private async Task RecoverAsync(BeginningGate gate, bool registers, Func<string?>? tokenOfItsModel, CancellationToken stopping)
    {
        using var stoppingShutsTheGate = stopping.Register(gate.Stop);
        try
        {
            HeldRunsListing? listing;
            try { listing = await ListUntilAnsweredAsync(stopping); }
            finally { gate.LetRunsBegin(); }

            if (registers)
            {
                if (await gateway.RegisterUntilSettledAsync(port, stopping))
                    logger.LogInformation("Phloem orchestrator registered with mycelium");
                else
                    logger.LogWarning("Phloem orchestrator is not registered with mycelium; start-up recovery runs regardless");
            }
            if (listing is null) return;

            // Sent first, so a run that the recovery below ends reports its start before its end.
            var owed = executor.SendOwedReports(listing);
            if (owed > 0) logger.LogInformation("Sending again the reports {Count} run(s) started by a state entry still owe", owed);
            var waits = await executor.RecoverWaitsAsync(listing, CancellationToken.None);
            if (waits.Resumed > 0) logger.LogInformation("Resumed {Count} run(s) whose wait was answered while the orchestrator was away", waits.Resumed);
            if (waits.WatchedAgain > 0) logger.LogInformation("Watched again for {Count} waiting node run(s) whose watch was missing a relationship", waits.WatchedAgain);
            var carriedOn = await executor.RecoverUnfinishedAsync(listing, CancellationToken.None);
            if (carriedOn > 0) logger.LogInformation("Carried {Count} run(s) on from a node that was trying or in the middle of a call", carriedOn);
            var queued = await executor.RecoverQueuedAsync(listing, tokenOfItsModel);
            if (queued > 0) logger.LogInformation("Queued {Count} run(s) again that had not begun", queued);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Error during Phloem startup registration");
        }
    }

    // A listing refused or failed leaves nothing to recover, and runs begin all the same.
    private async Task<HeldRunsListing?> ListUntilAnsweredAsync(CancellationToken stopping)
    {
        for (var asks = 1; ; asks++)
        {
            try
            {
                return await executor.ListHeldRunsAsync(stopping);
            }
            catch (Exception notYet) when (!stopping.IsCancellationRequested && MayAnswerLater(notYet))
            {
                if (asks == 1)
                    logger.LogWarning("Mycelium could not list the runs this orchestrator holds yet ({Why}); it is asked again, each pause longer, until it can",
                        notYet.Message);
                await _pause(AskingAgain.PauseAfter(asks), stopping);
            }
            catch (Exception refused) when (!stopping.IsCancellationRequested)
            {
                logger.LogError(refused, "The runs this orchestrator holds could not be listed, so nothing is recovered and runs begin");
                return null;
            }
        }
    }

    private static bool MayAnswerLater(Exception error) => error switch
    {
        HttpRequestException { StatusCode: null or HttpStatusCode.ServiceUnavailable or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests } => true,
        TaskCanceledException => true,
        _ => false,
    };
}
