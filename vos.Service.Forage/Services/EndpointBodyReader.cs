using vos.Service.Shared;

namespace vos.Service.Forage.Services;

public sealed class EndpointBodyReader : MyceliumClientBase, IEndpointBodyReader
{
    private readonly string _fetcherSubdomain;

    public TimeSpan WaitForAPassedOnRequest { get; }

    public EndpointBodyReader(
        IHttpClientFactory httpClientFactory,
        ILogger<EndpointBodyReader> logger,
        string myceliumUrl,
        LaunchToken? launchToken,
        string fetcherSubdomain,
        TimeSpan waitForAPassedOnRequest,
        string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
        _fetcherSubdomain = fetcherSubdomain;
        WaitForAPassedOnRequest = waitForAPassedOnRequest;
    }

    // No subject is named because nothing is written: the registration carries no reshape expression, so
    // the fetching service has no reading to put anywhere.
    public async Task<EndpointReply> ReadAsync(
        string endpointName,
        IReadOnlyDictionary<string, string> addressParameters,
        TimeSpan? answerWithin,
        CancellationToken cancellationToken)
    {
        // Mycelium's limit on the passed-on request ends a call to a provider that goes quiet. This bound is
        // the backstop for a broker that does not answer at all.
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var within = answerWithin is { } left && left < WaitForAPassedOnRequest ? left : WaitForAPassedOnRequest;
        bounded.CancelAfter(within);

        try
        {
            var client = await CreateAuthenticatedClientAsync(WaitForAPassedOnRequest);
            var response = await client.PostAsJsonAsync(
                $"{MyceliumUrl}/api/endpoints/{Uri.EscapeDataString(_fetcherSubdomain)}",
                new { endpointName, addressParameters }, bounded.Token);
            if (response.IsSuccessStatusCode)
                return new EndpointReply.Answered(await response.Content.ReadAsStringAsync(bounded.Token));

            // The answer is left out, because a provider can repeat the address it was asked at, which holds a key and
            // where the site is.
            Logger.LogWarning("Reading {Endpoint} through {Subdomain} was answered {Status}",
                endpointName, _fetcherSubdomain, (int)response.StatusCode);
            return new EndpointReply.Refused($"{endpointName} was answered {(int)response.StatusCode}.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Logger.LogWarning("Reading {Endpoint} through {Subdomain} was not answered within {Seconds} seconds",
                endpointName, _fetcherSubdomain, within.TotalSeconds);
            return new EndpointReply.Refused($"{endpointName} gave no answer in the time it had.");
        }
        catch (Exception exception)
        {
            Logger.LogWarning(exception, "Reading {Endpoint} through {Subdomain} failed",
                endpointName, _fetcherSubdomain);
            return new EndpointReply.Refused($"{endpointName} could not be reached.");
        }
    }
}
