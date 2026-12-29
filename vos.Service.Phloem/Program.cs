using System.Text.Json;
using vos.Service.Auth;
using vos.Service.Shared;
using vos.Service.Shared.Hosting;
using vos.Service.Shared.Configuration;
using vos.Service.Shared.Subscriptions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

var launchSettings = ServiceLaunchSettings.Parse(args, builder.Configuration);
if (launchSettings == null)
{
    Console.WriteLine(ServiceLaunchSettings.UsageMessage);
    Environment.Exit(1);
    return 1;
}

var servicePort = launchSettings.Port;
var myceliumUrl = launchSettings.MyceliumUrl;
var launchToken = builder.Services.AddLaunchToken(launchSettings.Token, myceliumUrl);
var apiKey = launchSettings.ApiKey;
var verificationKey = launchSettings.VerificationKey;

var isTestingEnv = builder.Environment.IsEnvironment("Testing");
ServiceHost.ConfigureLogging("Phloem", "phloem-.log", launchSettings.LogDirectory, writeToFile: launchSettings.LogToFile && !isTestingEnv);

try
{
    Log.Information("VillageOS Phloem Orchestrator — Port: {Port}, Mycelium: {MyceliumUrl}", servicePort, myceliumUrl);

    builder.Host.UseSerilog();
    builder.WebHost.UseUrls($"http://localhost:{servicePort}");
    builder.Services.AddHttpClient();

    builder.AddMyceliumSignIn(verificationKey, launchSettings.Issuer, launchSettings.Audience);

    builder.Services.AddSingleton(sp =>
        new MyceliumGateway(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<ILogger<MyceliumGateway>>(),
            myceliumUrl,
            sp.GetRequiredService<ModelClock>(),
            launchToken, apiKey: apiKey) { Served = sp.GetRequiredService<ServedModels>() });
    builder.Services.AddSingleton<IMyceliumGateway>(sp => sp.GetRequiredService<MyceliumGateway>());
    builder.Services.AddServiceTokenExchange(myceliumUrl);
    builder.Services.AddModelClock<MyceliumGateway>("Phloem");
    builder.Services.AddSingleton(sp => new ServedModels(
        sp.GetRequiredService<ModelTokens>(), ModelTokens.LaunchModelOf(launchToken), sp.GetRequiredService<BeginningGate>()));
    builder.Services.AddSingleton<BeginningGate>();
    builder.Services.AddSingleton<PipelineExecutor>();
    builder.Services.AddSingleton<PipelineStarter>();
    builder.Services.AddHostedService<CadenceKeeper>();
    builder.Services.AddHostedService<WaitTimeKeeper>();

    var app = builder.Build();

    app.UseAuthentication();
    app.UseAuthorization();
    app.UseMyceliumModelToken();
    app.MapModelHandOver(app.Services.GetRequiredService<ModelTokens>());

    var startUp = new StartUpSequence(
        app.Services.GetRequiredService<MyceliumGateway>(),
        app.Services.GetRequiredService<PipelineExecutor>(),
        app.Services.GetRequiredService<BeginningGate>(),
        app.Services.GetRequiredService<ILogger<StartUpSequence>>(),
        servicePort);
    startUp.ServeEachModelHandedOver(
        app.Services.GetRequiredService<ModelTokens>(), app.Services.GetRequiredService<ServedModels>(), app.Lifetime.ApplicationStopping);
    app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(() => startUp.RunAsync(app.Lifetime.ApplicationStopping)));

    // Takes { pipelineId, params? }, runs the pipeline to its end, and answers with the result.
    var handleEndpoint = app.MapPost("/handle", async (
        HttpContext httpContext, PipelineExecutor executor, PipelineStarter starter, IServiceTokenExchange exchange, ILogger<Program> log) =>
    {
        var timings = new AnswerTimings();
        JsonElement root;
        try
        {
            using var doc = await JsonDocument.ParseAsync(httpContext.Request.Body, cancellationToken: httpContext.RequestAborted);
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Results.BadRequest(new { error = "Request body must be valid JSON." });
        }

        var trigger = SpawnTrigger.Resolve(root);
        var target = trigger.Kind == SpawnKind.Http ? trigger.PipelineId : trigger.TargetId;
        try
        {
            var answer = await AnswerAsync(httpContext, executor, starter, exchange, log, trigger, timings);
            log.LogInformation("Answered {StatusCode} for {TargetId} in {TotalMilliseconds} ms: {Steps}",
                (answer as IStatusCodeHttpResult)?.StatusCode, target, timings.TotalMilliseconds, timings.Steps);
            return answer;
        }
        catch (Exception ex)
        {
            log.LogWarning("Gave no answer for {TargetId} after {TotalMilliseconds} ms: {Steps}; {Failure}",
                target, timings.TotalMilliseconds, timings.Steps, ex.Message);
            throw;
        }
    });
    handleEndpoint.RequireAuthorization();

    static async Task<IResult> AnswerAsync(
        HttpContext httpContext, PipelineExecutor executor, PipelineStarter starter, IServiceTokenExchange exchange, ILogger<Program> log,
        SpawnTrigger trigger, AnswerTimings timings)
    {
        if (trigger.Kind == SpawnKind.Invalid)
            return Results.BadRequest(new { error = trigger.Error });

        // The broker's name for this call in its request log. A call without one, or with one that is not an
        // identifier, still runs; the run simply records no request.
        var requestId = Guid.TryParse(httpContext.Request.Headers[RequestLogHeader].ToString(), out var named) ? named : (Guid?)null;
        RunSubject? heldSubject = null;
        if (trigger.Kind == SpawnKind.Http)
        {
            var reading = await timings.TimeAsync("reading the subject", () => starter.ReadSubjectAsync(trigger.Parameters, httpContext.RequestAborted));
            if (reading.Refusal is not null)
                return Results.BadRequest(new { error = reading.Refusal });
            heldSubject = reading.Subject;
        }

        var held = await timings.TimeAsync("swapping the call's token",
            () => HeldModelToken.SwapFromTheCallAsync(exchange, log, httpContext.RequestAborted));
        if (held is null)
            return Results.Json(
                new { error = "Mycelium would not swap this call's token for one that outlasts the run" },
                statusCode: StatusCodes.Status503ServiceUnavailable);

        IResult? answer = null;
        await held.ActAsync(async () => answer = await AnswerUnderTheHeldTokenAsync(httpContext, executor, starter, trigger, timings, requestId, heldSubject));
        return answer!;
    }

    static async Task<IResult> AnswerOnceRecordedAsync(
        HttpContext httpContext, AnswerTimings timings, Guid runId, Guid pipelineId, Func<TaskCompletionSource<string?>, Task<PipelineRunResult>> runAsync)
    {
        var recorded = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = Task.Run(() => LoggingAFailureAsync(runId, pipelineId, () => runAsync(recorded)));
        await timings.TimeAsync("recording the run", () => Task.WhenAny(recorded.Task, running).WaitAsync(httpContext.RequestAborted));
        if (recorded.Task.Exception?.InnerException is RefusedByTheModelException refused)
            return Results.BadRequest(new { error = refused.Message });
        return recorded.Task.IsCompleted
            ? Results.Ok(new { success = true, accepted = true, runId, pipelineId })
            : Results.Json(new { error = (await running).Error }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    static async Task<PipelineRunResult> LoggingAFailureAsync(Guid runId, Guid pipelineId, Func<Task<PipelineRunResult>> runAsync)
    {
        try
        {
            return await runAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Pipeline run {RunId} ({PipelineId}) failed", runId, pipelineId);
            return PipelineRunResult.Failed(runId, pipelineId, ex.Message);
        }
    }

    static async Task<IResult> AnswerUnderTheHeldTokenAsync(
        HttpContext httpContext, PipelineExecutor executor, PipelineStarter starter, SpawnTrigger trigger, AnswerTimings timings,
        Guid? requestId, RunSubject? heldSubject)
    {
        switch (trigger.Kind)
        {
            case SpawnKind.Http when trigger.Async:
                // A detached token lets the run outlive the request.
                var asyncRunId = Guid.NewGuid();
                return await AnswerOnceRecordedAsync(httpContext, timings, asyncRunId, trigger.PipelineId, recorded =>
                    executor.RunAsync(trigger.PipelineId, trigger.Parameters, CancellationToken.None, asyncRunId,
                        subject: heldSubject, requestId: requestId, rehearsal: trigger.Rehearsal, recorded: recorded));

            case SpawnKind.Http:
                // The caller, such as a program, waits for the result.
                var result = await executor.RunAsync(trigger.PipelineId, trigger.Parameters, httpContext.RequestAborted, subject: heldSubject, requestId: requestId, rehearsal: trigger.Rehearsal, waitsForItsPlace: true);
                return Results.Ok(result);

            case SpawnKind.Relationship when trigger.RelationshipId is { } written
                && await timings.TimeAsync("checking for a stop", () => executor.ReadStopDeliveryAsync(written, httpContext.RequestAborted))
                    is var delivery && delivery != StopDelivery.NotAStop:
                // A stop request written along the orchestrator's own connection: to a run, or to a Thing whose runs
                // it stops. Acknowledged first, since a run under way stops only at its next step. A stop sent again
                // after it was answered stops nothing, so a run of the Thing started since keeps going.
                if (delivery == StopDelivery.Answered)
                    return Results.Ok(new { success = true, accepted = true, stops = trigger.TargetId, alreadyAnswered = true });
                if (trigger.Subject is not { } stopRequest)
                    return Results.BadRequest(new { error = "A stop names no stop request as its subject." });
                var stopping = trigger.TargetId;
                _ = Task.Run(async () =>
                {
                    try { await executor.StopAsync(stopRequest.Id, stopping, written, CancellationToken.None); }
                    catch (Exception ex) { Log.Error(ex, "Stopping the runs of {TargetId} failed", stopping); }
                });
                return Results.Ok(new { success = true, accepted = true, stops = stopping });

            case SpawnKind.Relationship when await executor.TakesAsAnAnswerAsync(trigger.TargetId, trigger.CallFailedWith, timings, httpContext.RequestAborted):
                // The answer to a wait comes as a state entry whose target is the waiting node run. It is acknowledged
                // before the run carries on, which can take longer than the broker waits.
                return Results.Ok(new { success = true, accepted = true, resumes = trigger.TargetId });

            case SpawnKind.Relationship:
                // A relationship the broker sends — a `X runs Pipeline` write or a Thing entering a watched state —
                // fires while Mycelium waits ~15s, so it is answered once the run is recorded and the pipeline runs in the
                // background. A run that cannot be recorded now is answered 503, which the broker sends again. A start that
                // fits no pipeline, or fits two equally, or whose run the model refuses, is refused with 400: the broker
                // records that as refused rather than failed, and nothing retries it.
                var relationship = trigger.RelationshipId;
                if (relationship is { } sentBefore
                    && await timings.TimeAsync("checking for the run it already started",
                        () => executor.RunStartedByAsync(sentBefore, httpContext.RequestAborted)) is { } alreadyStarted)
                    return Results.Ok(new { success = true, accepted = true, runId = alreadyStarted, alreadyStarted = true });

                var start = await timings.TimeAsync("finding the pipeline it starts",
                    () => starter.ResolveAsync(trigger.TargetId, relationship, trigger.Subject?.Id, httpContext.RequestAborted));
                if (!start.Started)
                    return Results.BadRequest(new { error = start.Refusal });

                var pipelineId = start.PipelineId!.Value;
                var runParameters = trigger.Parameters;
                var subject = trigger.Subject;
                var callRecordId = start.CallRecordId;
                var runId = relationship is { } startedBy ? PipelineExecutor.RunStartedBy(startedBy) : Guid.NewGuid();
                Task<PipelineRunResult> RunAsync(TaskCompletionSource<string?>? recorded) =>
                    executor.RunAsync(pipelineId, runParameters, CancellationToken.None, runId, subject: subject, requestId: requestId,
                        callRecordId: callRecordId, startsOnce: relationship is not null, recorded: recorded);
                if (callRecordId is null) return await AnswerOnceRecordedAsync(httpContext, timings, runId, pipelineId, RunAsync);

                // Not waited for: a run started by a state entry reports to its call record, even when it could not be recorded.
                _ = Task.Run(() => LoggingAFailureAsync(runId, pipelineId, () => RunAsync(recorded: null)));
                return Results.Ok(new { success = true, accepted = true, runId, pipelineId });

            case SpawnKind.StartAgain:
                var (startedAgain, notStartedAgain) = await executor.StartAgainAsync(trigger.TargetId, httpContext.RequestAborted);
                return startedAgain is { } freshRunId
                    ? Results.Ok(new { success = true, accepted = true, runId = freshRunId, startsAgain = trigger.TargetId })
                    : Results.BadRequest(new { error = notStartedAgain });

            case SpawnKind.CarryOn:
            default:
                return await executor.CarryOnAsync(trigger.TargetId, httpContext.RequestAborted) is { } notCarriedOn
                    ? Results.BadRequest(new { error = notCarriedOn })
                    : Results.Ok(new { success = true, accepted = true, runId = trigger.TargetId });
        }
    }

    app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "Phloem" }));

    var shutdownEndpoint = app.MapPost("/shutdown", (IHostApplicationLifetime lifetime) =>
    {
        _ = Task.Run(async () => { await Task.Delay(300); lifetime.StopApplication(); });
        return Results.Ok(new { message = "Shutting down Phloem" });
    });
    shutdownEndpoint.RequireStopToken();

    app.Run();
}
catch (Exception error)
{
    return ServiceHost.FailedToStart("Phloem", error);
}
finally
{
    Log.CloseAndFlush();
}

return 0;

// Exposed to WebApplicationFactory<Program> in the test project.
public partial class Program
{
    // The header the broker names each call's request-log entry in.
    internal const string RequestLogHeader = "Vos-Request-Id";
}
