using System.Runtime.ExceptionServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Debugging;
using Serilog.Events;
using vos.Service.Shared.Configuration;

namespace vos.Service.Shared.Hosting;

// The startup every service shares: where it writes its log, how it announces itself to the broker,
// and the endpoints the broker calls to check on it and stop it. What a service does with a request
// is its own; everything here is not.
public static class ServiceHost
{
    private const int ShutdownDelayMilliseconds = 300;

    // Told to the broker at registration, so its log routes can find this service's file.
    public static string? LogFilePrefix { get; private set; }

    // Only a folder the service was given is told, because the broker finds the default one beside the executable its connection declares.
    public static string? LogDirectory { get; private set; }

    public static string LogFilePrefixOf(string logFileName) => Path.GetFileNameWithoutExtension(logFileName);

    private const string LogLineTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}";

    // Whatever started the service captures its standard output, so every line goes to the console in every environment.
    public static void ConfigureLogging(string serviceName, string logFileName, string? logDirectory, bool writeToFile = true)
    {
        LogFilePrefix = writeToFile ? LogFilePrefixOf(logFileName) : null;
        LogDirectory = writeToFile && logDirectory is not null ? Path.GetFullPath(logDirectory) : null;
        SelfLog.Enable(Console.Error);
        var configuration = LevelsAndEnrichment(serviceName)
            .WriteTo.Console(outputTemplate: LogLineTemplate);

        // Tests write no log file, because tests writing files on a shared build agent can fail at random.
        if (writeToFile)
        {
            var folder = logDirectory ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "logs");

            // Not shared: each service writes a file of its own name, and the lock a shared file takes across
            // processes cannot be created when the broker passes no TMPDIR.
            configuration = configuration.WriteTo.File(
                path: Path.Combine(folder, logFileName),
                rollingInterval: RollingInterval.Day,
                outputTemplate: LogLineTemplate);
        }

        Log.Logger = configuration.CreateLogger();
    }

    internal static LoggerConfiguration LevelsAndEnrichment(string serviceName) =>
        new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", serviceName);

    // Whatever started the service reads its exit code and standard error, not its log file. A test host stops a
    // service by throwing HostAbortedException out of its entry point, which is not a failure.
    public static int FailedToStart(string serviceName, Exception error)
    {
        if (error is HostAbortedException) ExceptionDispatchInfo.Throw(error);
        Log.Fatal(error, "{Service} terminated unexpectedly", serviceName);
        Console.Error.WriteLine($"{serviceName} could not start: {error.Message}");
        return 1;
    }

    public static IServiceCollection AddMyceliumRegistration(
        this IServiceCollection services, string serviceName, ServiceLaunchSettings launchSettings) =>
        services.AddHostedService(provider => new MyceliumRegistration(
            provider.GetRequiredService<EndpointServiceMyceliumClient>(), serviceName, launchSettings,
            provider.GetService<TimeProvider>() ?? TimeProvider.System));

    // The clock this service stamps model values with, kept on the broker's. Registered as ModelClock
    // rather than as the injected TimeProvider, because a service also measures real durations of its
    // own — how long a verification code stays good, when a token is due for replacement — and those are
    // not the model's business however fast a simulation runs.
    public static IServiceCollection AddModelClock<TClient>(this IServiceCollection services, string serviceName)
        where TClient : MyceliumClientBase
    {
        services.AddSingleton<ModelClock>();
        return services.AddHostedService(provider => new ModelClockFollower(
            provider.GetRequiredService<ModelClock>(),
            cancellationToken => provider.GetRequiredService<TClient>().ListenForModelClockAsync(cancellationToken),
            provider.GetRequiredService<ILogger<ModelClockFollower>>(),
            serviceName,
            ModelClockReconnectDelay));
    }

    // How long a change of the clock can go unheard: the stream carries a change as it happens, and a
    // dropped stream is opened again, and the clock read again, after this.
    public static readonly TimeSpan ModelClockReconnectDelay = TimeSpan.FromSeconds(2);

    // Returns nothing to gate on, unlike MapShutdown: the broker polls /health to decide whether the
    // service is alive, and it cannot do that behind authentication. The process id is how the broker
    // measures a service it did not start itself — it holds no handle to such a process.
    public static void MapHealth(this WebApplication app, string serviceName) =>
        app.MapGet("/health", () => new { status = "Healthy", service = serviceName, processId = Environment.ProcessId });

    // For a service the broker registers. The statistics name its registration, so a service that keeps no
    // registration maps health alone.
    public static void MapHealthAndStats(
        this WebApplication app, string serviceName, string myceliumUrl)
    {
        app.MapHealth(serviceName);

        app.MapGet("/stats", (EndpointServiceMyceliumClient client) => new
        {
            service = serviceName,
            version = "1.0.0",
            handlerId = client.HandlerId.ToString(),
            myceliumUrl,
        });
    }

    // The reply is sent before the host stops, so the caller sees the acknowledgement rather than a
    // dropped connection.
    public static RouteHandlerBuilder MapShutdown(this WebApplication app, string serviceName)
    {
        return app.MapPost("/shutdown", (IHostApplicationLifetime lifetime) =>
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(ShutdownDelayMilliseconds);
                lifetime.StopApplication();
            });

            return new { message = $"Shutting down {serviceName} service" };
        });
    }
}
