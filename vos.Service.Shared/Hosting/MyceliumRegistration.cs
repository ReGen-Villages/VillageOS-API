using Microsoft.Extensions.Hosting;
using Serilog;
using vos.Service.Shared.Configuration;

namespace vos.Service.Shared.Hosting;

// Announces the service to the broker when it comes up. It does not withdraw the registration on
// shutdown: the broker's liveness monitor removes a registration after repeated failed health checks,
// unless the broker supervises the service, and a service may delete only the registration it made itself.
internal sealed class MyceliumRegistration : IHostedService
{
    private readonly EndpointServiceMyceliumClient _client;
    private readonly string _serviceName;
    private readonly int _port;
    private readonly TimeSpan _checkEvery;
    private readonly string? _unusableCheck;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stopping = new();

    public MyceliumRegistration(EndpointServiceMyceliumClient client, string serviceName, ServiceLaunchSettings launchSettings, TimeProvider time)
    {
        _client = client;
        _serviceName = serviceName;
        _port = launchSettings.Port;
        _checkEvery = launchSettings.RegistrationCheckEvery;
        _unusableCheck = launchSettings.UnusableRegistrationCheck;
        _time = time;
    }

    // Registration runs off the startup path: a broker that is slow, absent or refusing must not
    // stop the service coming up, so the service serves while it is asked again.
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var stopping = _stopping.Token;
        if (_unusableCheck is not null)
            Log.Warning("--registrationCheckSeconds={Given} is not a whole number of seconds above 0, so {Service} checks its registration every {Seconds} seconds",
                _unusableCheck, _serviceName, _checkEvery.TotalSeconds);
        _ = Task.Run(async () =>
        {
            try
            {
                var registered = await RegisterAsync(stopping);
                Log.Information("{Service} service {Status} with mycelium",
                    _serviceName, registered ? "registered" : "failed to register");
                if (registered)
                    await KeepRegisteredAsync(stopping);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
            }
            // RegisterAsync handles its own network failures but validates the payload outside that
            // guard, so a schema violation still reaches here. Unhandled, it would abort startup.
            catch (Exception exception)
            {
                Log.Error(exception, "Error during {Service} startup registration", _serviceName);
            }
        }, CancellationToken.None);

        return Task.CompletedTask;
    }

    private Task<bool> RegisterAsync(CancellationToken stopping) =>
        _client.RegisterUntilSettledAsync(_port, ServiceHost.LogFilePrefix, ServiceHost.LogDirectory, _time, stopping);

    // A broker that restarted, or whose liveness check removed the registration, answers 404 until the service registers again.
    private async Task KeepRegisteredAsync(CancellationToken stopping)
    {
        while (true)
        {
            await Task.Delay(_checkEvery, _time, stopping);
            if (await _client.RegistrationStandingAsync() != RegistrationStanding.Gone)
                continue;
            Log.Warning("Mycelium no longer holds the {Service} registration, so it is made again", _serviceName);
            await RegisterAsync(stopping);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _stopping.Cancel();
        return Task.CompletedTask;
    }
}
