using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace vos.Service.Shared.Subscriptions;

public static class ServiceTokenExchangeRegistration
{
    public static IServiceCollection AddServiceTokenExchange(this IServiceCollection services, string myceliumUrl)
    {
        services.TryAddSingleton<IServiceTokenExchange>(provider => new ServiceTokenExchange(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<ILogger<ServiceTokenExchange>>(), myceliumUrl));
        return services;
    }
}

// Trades a bearer a daemon already holds for one that outlives the request it arrived on.
public interface IServiceTokenExchange
{
    Task<ServiceTokenExchangeAnswer> ExchangeAsync(string bearer, CancellationToken cancellationToken = default);
}

// Asking again after a refusal gets the same answer; asking again after no answer may not.
public sealed record ServiceTokenExchangeAnswer(ModelScopedBearer? Issued, bool Refused)
{
    public static readonly ServiceTokenExchangeAnswer RefusedByTheBroker = new(null, true);

    public static readonly ServiceTokenExchangeAnswer NotAnswered = new(null, false);

    public static ServiceTokenExchangeAnswer IssuedAs(ModelScopedBearer? bearer) => bearer is null ? NotAnswered : new(bearer, false);
}

// The bearer forwarded with a /handle call names the caller's model but expires in minutes, and a change
// subscription has to outlast that. Mycelium mints a full-lifetime replacement for whoever already holds a
// valid one, reading the model from the token rather than the request — so this asks for nothing and can
// reach no project the caller could not already.
public sealed class ServiceTokenExchange : IServiceTokenExchange
{
    private const string Route = "/oauth/token";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger _logger;
    private readonly string _myceliumUrl;

    public ServiceTokenExchange(IHttpClientFactory httpClientFactory, ILogger logger, string myceliumUrl)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _myceliumUrl = myceliumUrl;
    }

    public async Task<ServiceTokenExchangeAnswer> ExchangeAsync(string bearer, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var exchange = new FormUrlEncodedContent([
                new("grant_type", "urn:ietf:params:oauth:grant-type:token-exchange"),
                new("subject_token", bearer),
                new("subject_token_type", "urn:ietf:params:oauth:token-type:access_token"),
            ]);

            var response = await client.PostAsync($"{_myceliumUrl}{Route}", exchange, cancellationToken);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _logger.LogWarning("Mycelium refused to extend a service token ({Status})", (int)response.StatusCode);
                return ServiceTokenExchangeAnswer.RefusedByTheBroker;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Mycelium could not extend a service token ({Status})", (int)response.StatusCode);
                return ServiceTokenExchangeAnswer.NotAnswered;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var issued = JsonSerializer.Deserialize<JsonElement>(body);
            var extended = ModelScopedBearer.Read(
                issued.TryGetProperty("access_token", out var token) ? token.GetString() : null);

            if (extended is null)
                _logger.LogWarning("Mycelium returned a service token this service cannot read");

            return ServiceTokenExchangeAnswer.IssuedAs(extended);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not extend a service token");
            return ServiceTokenExchangeAnswer.NotAnswered;
        }
    }
}
