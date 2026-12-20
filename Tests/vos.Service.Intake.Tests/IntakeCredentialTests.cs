using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using vos.Service.Intake.Services;
using vos.Tests.Shared;
using Xunit;
using static vos.Service.Intake.Tests.ModelStub;

namespace vos.Service.Intake.Tests;

// What this service authenticates with. Nothing launches it, so no short-lived token is ever minted
// for it and an API key is the only credential it can hold — which is why the key reaching the clients
// it calls the broker with is worth a test of its own.
//
// These go through the host rather than building a client by hand. A credential that never leaves
// configuration is invisible to a test that constructs the client itself and passes the key in.
public class IntakeCredentialTests
{
    private const string TicketHeader = "X-Submission-Ticket";
    private const string TheKey = "vos_sk_a-key-the-broker-would-accept";

    // The address the submission names, and therefore the one it verifies.
    private const string AnasAddress = "ana.ferreira@example.pt";

    private static readonly string WillowBendDocument =
        ("{'submissionId':'" + WillowBend.SubmissionId + "',"
         + "'project':{'name':'Willow Bend Regeneration'},"
         + "'contact':{'name':'Ana Ferreira','emailAddress':'" + AnasAddress + "'},"
         + "'site':{'name':'Willow Bend','population':320},"
         + "'parcel':{'boundarySource':'" + WillowBend.Word("generated-from-stated-area") + "','boundary':["
         + "{'latitude':39.4988,'longitude':-8.4168},{'latitude':39.5036,'longitude':-8.4168},"
         + "{'latitude':39.5036,'longitude':-8.4106},{'latitude':39.4988,'longitude':-8.4106}]}}")
        .Replace('\'', '"');

    private static bool IsTokenExchange(HttpRequestMessage request) =>
        request.RequestUri!.AbsolutePath == TokenRoute.Path;

    [Fact]
    public async Task A_service_holding_only_a_key_reaches_a_broker_that_demands_one()
    {
        await using var factory = new IntakeWebApplicationFactory
        {
            Token = null,
            ApiKey = TheKey,
            HandlerCallback = BrokerDemandingTheKey,
        };
        using var client = factory.CreateClient();

        var response = await SubmitAsync(factory, client, WillowBendDocument);

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "the key is the only credential this service can hold, so a broker that demands one must be reachable");
    }

    [Fact]
    public async Task Every_exchange_the_service_makes_carries_the_key_it_was_given()
    {
        var exchangesWithoutTheKey = 0;
        await using var factory = new IntakeWebApplicationFactory
        {
            Token = null,
            ApiKey = TheKey,
        };
        factory.HandlerCallback = request =>
        {
            if (IsTokenExchange(request) && !CarriesTheKey(request)) exchangesWithoutTheKey++;
            return BrokerDemandingTheKey(request);
        };
        using var client = factory.CreateClient();

        await SubmitAsync(factory, client, WillowBendDocument);

        exchangesWithoutTheKey.Should().Be(0,
            "a client built without the key authenticates as nobody, and a submission is refused for a "
            + "reason whoever sent it cannot act on");
    }

    [Fact]
    public async Task A_form_asked_for_while_the_broker_refuses_the_key_is_unavailable_and_answered_once_it_accepts_it()
    {
        var refusing = true;
        await using var factory = new IntakeWebApplicationFactory { Token = null, ApiKey = TheKey };
        factory.HandlerCallback = request => refusing && IsTokenExchange(request)
            ? TokenRoute.Refused(HttpStatusCode.ServiceUnavailable, "temporarily_unavailable", "The model is loading.")
            : BrokerDemandingTheKey(request);
        using var client = factory.CreateClient();

        using var refused = await client.GetAsync("/submissions/form");

        refused.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        refused.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromSeconds(10));
        (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()
            .Should().Be("serviceUnavailable");

        refusing = false;
        var mycelium = factory.Services.GetRequiredService<IntakeMyceliumClient>();
        await Settle.UntilAsync(async () => await mycelium.GetTokenAsync() != null,
            "the key is exchanged again once the broker accepts it");
        (await client.GetAsync("/submissions/form")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // A broker that mints a token for a caller presenting the key and refuses one for a caller
    // presenting none — which is what the deployed broker does. The answer states a lifetime, because
    // the service refuses an answer that states none.
    private static HttpResponseMessage BrokerDemandingTheKey(HttpRequestMessage request)
    {
        if (!IsTokenExchange(request)) return Holds(request);

        return CarriesTheKey(request)
            ? TokenRoute.Granted(TestTokens.For(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(30)), 30 * 60)
            : TokenRoute.Refused(HttpStatusCode.Unauthorized, "invalid_client", "The key is not recognised.");
    }

    private static bool CarriesTheKey(HttpRequestMessage request) => TokenRoute.Read(request).Secret == TheKey;

    // The whole exchange a submitter makes. Only the last of it reaches the broker — verifying
    // an address is between this service and the person reading their mail — which is what leaves the
    // token exchange below as the one thing these tests are about.
    private static async Task<HttpResponseMessage> SubmitAsync(
        IntakeWebApplicationFactory factory, HttpClient client, string document)
    {
        (await client.PostAsJsonAsync("/submissions/verification", new { emailAddress = AnasAddress }))
            .EnsureSuccessStatusCode();

        var ticket = await client.PostAsJsonAsync(
            "/submissions/ticket",
            new { emailAddress = AnasAddress, code = factory.Mailer.CodeSentTo(AnasAddress) });
        ticket.EnsureSuccessStatusCode();
        var value = (await ticket.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString()!;

        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions")
        {
            Content = new StringContent(document, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(TicketHeader, value);
        return await client.SendAsync(request);
    }
}
