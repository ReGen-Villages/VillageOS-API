using System.Text;
using System.Text.Json;
using vos.Service.Metabolism.Configuration;
using vos.Service.Shared;

namespace vos.Service.Metabolism.Services;

public class MyceliumClient : MyceliumClientBase
{
    private readonly ResourceDirection _direction;

    public MyceliumClient(IHttpClientFactory httpClientFactory, ILogger<MyceliumClient> logger, string myceliumUrl, ResourceDirection direction, LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
        _direction = direction;
    }

    private const string AdjustmentsSchemaId = "https://villageos/contracts/adjustments-request.schema.json";

    // Payload shape lives in a virtual builder so tests can inject a malformed object to
    // exercise the validation paths. Default returns the production wire shape.
    protected virtual object BuildAdjustmentsPayload(string targetId, string propertyPath, string relationshipId, decimal amount) => new
    {
        entries = new object[]
        {
            new { thingId = targetId, propertyName = propertyPath, amount, decrement = _direction.LowersTheTarget },
            new { relationshipId, propertyName = _direction.TrackingPropertyName, amount },
        },
    };

    // The target and the relationship's running total move in one commit, so the two always agree.
    public async Task MoveQuantityAsync(string targetId, string propertyPath, string relationshipId, decimal amount)
    {
        var json = JsonSerializer.Serialize(BuildAdjustmentsPayload(targetId, propertyPath, relationshipId, amount));

        ValidateOutbound(json, AdjustmentsSchemaId);

        var client = await CreateAuthenticatedClientAsync(TimeSpan.FromSeconds(30));
        var response = await client.PostAsync(
            $"{MyceliumUrl}/api/adjustments", new StringContent(json, Encoding.UTF8, "application/json"));

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"POST adjustments failed ({response.StatusCode}): {await response.Content.ReadAsStringAsync()}");
    }
}
