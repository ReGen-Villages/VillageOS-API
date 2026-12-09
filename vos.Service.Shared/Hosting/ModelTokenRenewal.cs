using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Shared.Hosting;

public static class LaunchTokenRegistration
{
    public static LaunchToken? AddLaunchToken(this IServiceCollection services, string? token, string myceliumUrl)
    {
        if (string.IsNullOrEmpty(token)) return null;

        var launchToken = new LaunchToken(token);
        services.AddSingleton(new ModelTokens(launchToken));
        services.AddServiceTokenExchange(myceliumUrl);
        services.AddHostedService(provider => new ModelTokenRenewal(
            provider.GetRequiredService<ModelTokens>(),
            provider.GetRequiredService<IServiceTokenExchange>(),
            provider.GetRequiredService<ILogger<ModelTokenRenewal>>(),
            ModelScopedBearer.ReplacementCheckInterval));
        return launchToken;
    }
}

internal sealed class ModelTokenRenewal : BackgroundService
{
    private readonly ModelTokens _tokens;
    private readonly IServiceTokenExchange _exchange;
    private readonly ILogger _logger;
    private readonly TimeSpan _checkInterval;

    public ModelTokenRenewal(ModelTokens tokens, IServiceTokenExchange exchange, ILogger logger, TimeSpan checkInterval)
    {
        _tokens = tokens;
        _exchange = exchange;
        _logger = logger;
        _checkInterval = checkInterval;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_tokens.LaunchModelId is null)
        {
            _logger.LogInformation(
                "The token this service was launched with is not a service token, so the broker cannot swap it and it is not renewed");
            return;
        }

        while (true)
        {
            try
            {
                await Task.Delay(_checkInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await RenewDueAsync(DateTimeOffset.UtcNow, stoppingToken);
        }
    }

    internal async Task RenewDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        foreach (var held in _tokens.Bearers.Where(held => held.ModelId == _tokens.LaunchModelId))
            await RenewIfDueAsync(held, now, cancellationToken);
    }

    private async Task RenewIfDueAsync(ModelScopedBearer held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (held.ExpiresAt <= now)
        {
            _logger.LogError(
                "The token this service was launched with expired at {ExpiresAt} before it could be replaced; "
                + "the broker refuses this service's own calls until it is restarted", held.ExpiresAt);
            return;
        }

        if (!held.IsDueForReplacement(now, ModelScopedBearer.ReplacementLeadTime))
            return;

        var answer = await _exchange.ExchangeAsync(held.Token, cancellationToken);
        if (answer.Issued is not { } replacement)
        {
            _logger.LogWarning(
                "Could not replace the token this service was launched with; it tries again in {Interval}, "
                + "and the token expires at {ExpiresAt}", _checkInterval, held.ExpiresAt);
            return;
        }

        _tokens.Replace(held, replacement);
        _logger.LogInformation(
            "Replaced the token this service was launched with; the new one expires at {ExpiresAt}",
            replacement.ExpiresAt);
    }
}
