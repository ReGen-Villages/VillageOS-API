using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Models;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Intake.Tests;

// Served by Kestrel, because the in-memory test server enforces no request size limit and would pass whatever the route declares.
public class ASmallBodySentInChunksTests
{
    private const string Address = "someone@example.org";

    public static TheoryData<string, string> SmallBodyRoutes => new()
    {
        { "/submissions/parcel-at-position", RefusalCode.PositionMissing },
        { "/submissions/place-search", RefusalCode.QueryMissing },
        { "/submissions/plots-in-view", RefusalCode.PositionMissing },
        { "/submissions/verification", RefusalCode.EmailAddressMissing },
        { "/submissions/ticket", RefusalCode.EmailAddressMissing },
        { "/submissions/findings", RefusalCode.ReferenceAndAddressNeeded },
        { "/submissions/changes", RefusalCode.ReferenceAndAddressNeeded },
        { "/submissions/entrances", RefusalCode.ReferenceAndAddressNeeded },
        { "/submissions/layout-request", RefusalCode.ReferenceAndAddressNeeded },
    };

    private static long CapOf(string route) =>
        route == "/submissions/changes" ? SubmissionLimits.MaximumChangesBytes : SubmissionLimits.MaximumVerificationBytes;

    [Theory]
    [MemberData(nameof(SmallBodyRoutes))]
    public async Task Bug9391_A_body_over_the_cap_sent_in_chunks_is_refused_as_one_with_its_length_stated(string route, string refusal)
    {
        await using var factory = ServedByKestrel();
        using var client = SendingInChunks(factory);
        var ticket = route is "/submissions/findings" or "/submissions/changes" or "/submissions/entrances" or "/submissions/layout-request" ? await TicketForAsync(factory, client) : null;
        var body = AnswerableBodyFor(route, padding: new string('x', (int)CapOf(route)));

        var stated = await PostAsync(client, route, new StringContent(body, Encoding.UTF8, "application/json"), ticket);
        var chunked = await PostAsync(client, route, new InChunks(body), ticket);

        stated.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RefusalReading.ReadAsync(stated)).Code.Should().Be(refusal);
        chunked.StatusCode.Should().Be(HttpStatusCode.BadRequest, "a body over the cap is not read whether or not its length is stated");
        (await RefusalReading.ReadAsync(chunked)).Code.Should().Be(refusal);
    }

    [Fact]
    public async Task Bug9391_A_body_under_the_cap_sent_in_chunks_is_read()
    {
        await using var factory = ServedByKestrel();
        using var client = SendingInChunks(factory);

        var response = await PostAsync(client, "/submissions/verification",
            new InChunks(AnswerableBodyFor("/submissions/verification", padding: "")), ticket: null);

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        factory.Mailer.CodeSentTo(Address).Should().NotBeNullOrEmpty();
    }

    private static IntakeWebApplicationFactory ServedByKestrel()
    {
        var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = _ => ModelStub.Json(JsonSerializer.Serialize(
                new SnapshotReadResult(0, DeclaredModel.Seeded().Build()),
                new JsonSerializerOptions(JsonSerializerDefaults.Web))),
        };
        factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        return factory;
    }

    // The factory's own client states a body's length even when the content cannot, so its body never arrives in chunks.
    private static HttpClient SendingInChunks(IntakeWebApplicationFactory factory)
    {
        using var started = factory.CreateClient();
        return new HttpClient { BaseAddress = started.BaseAddress };
    }

    private static string AnswerableBodyFor(string route, string padding) => JsonSerializer.Serialize<object>(route switch
    {
        "/submissions/parcel-at-position" => new { latitude = 25.2, longitude = 55.4, padding },
        "/submissions/place-search" => new { query = "Harbour Road", padding },
        "/submissions/plots-in-view" => new { southLatitude = 25.0, westLongitude = 55.4, northLatitude = 25.1, eastLongitude = 55.5, zoom = 17, padding },
        "/submissions/verification" => new { emailAddress = Address, padding },
        "/submissions/ticket" => new { emailAddress = Address, code = "000000", padding },
        "/submissions/findings" or "/submissions/changes" or "/submissions/entrances" or "/submissions/layout-request" => new { submissionId = "a-submission", emailAddress = Address, padding },
        _ => throw new ArgumentOutOfRangeException(nameof(route), route, "not a small-body route"),
    });

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string route, HttpContent content, string? ticket)
    {
        // A server that refuses a body over the cap unread closes the connection, so no later request may reuse it.
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = content, Headers = { ConnectionClose = true } };
        if (ticket is not null) request.Headers.Add(SubmissionTicket.HeaderName, ticket);
        return await client.SendAsync(request);
    }

    private static async Task<string> TicketForAsync(IntakeWebApplicationFactory factory, HttpClient client)
    {
        (await client.PostAsJsonAsync("/submissions/verification", new { emailAddress = Address })).EnsureSuccessStatusCode();
        var exchanged = await client.PostAsJsonAsync("/submissions/ticket",
            new { emailAddress = Address, code = factory.Mailer.CodeSentTo(Address) });
        exchanged.EnsureSuccessStatusCode();
        return (await exchanged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString()!;
    }

    private sealed class InChunks : HttpContent
    {
        private readonly byte[] _bytes;

        public InChunks(string body)
        {
            _bytes = Encoding.UTF8.GetBytes(body);
            Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(_bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
