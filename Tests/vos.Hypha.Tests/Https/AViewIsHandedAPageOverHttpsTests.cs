using FluentAssertions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using vos.Hypha.Tests.Pages;
using Xunit;

namespace vos.Hypha.Tests.Https;

public class AViewIsHandedAPageOverHttpsTests
{
    private const string DeclaresWhenConnecting = "2025-11-25";
    private const string DeclaresInEachRequest = "2026-07-28";

    private static Task<HttpsServerUnderTest> ServerHoldingAPageAsync() =>
        HttpsServerUnderTest.StartOnAsync(MyceliumAnsweringFromTheRecording.Answer);

    private static McpClientOptions Speaking(string protocol, bool drawsViews)
    {
        var application = drawsViews ? APageIsHandedToAViewTests.DrawingViews() : new McpClientOptions();
        application.ProtocolVersion = protocol;
        return application;
    }

    private static Task<McpClient> ConnectedAsync(HttpsServerUnderTest server, string connection, string protocol, bool drawsViews) =>
        server.ConnectAsync(server.AccessTokenFor(connection), Speaking(protocol, drawsViews));

    private static async Task<bool> IsHandedThePageAsync(McpClient application)
    {
        CallToolResult answer = await application.CallToolAsync("read_page", APageIsHandedToAViewTests.TheFirstPageForItsFirstThing);
        answer.IsError.Should().NotBe(true, ServerUnderTest.TextOf(answer));
        ServerUnderTest.TextOf(answer).Should().Contain("readings");
        return answer.StructuredContent is not null;
    }

    [TheoryWhereTheViewIsBuilt]
    [InlineData(DeclaresWhenConnecting, true)]
    [InlineData(DeclaresWhenConnecting, false)]
    [InlineData(DeclaresInEachRequest, true)]
    [InlineData(DeclaresInEachRequest, false)]
    public async Task An_application_is_handed_the_page_only_where_it_declared_that_it_draws_views(string protocol, bool drawsViews)
    {
        await using var server = await ServerHoldingAPageAsync();
        var application = await ConnectedAsync(server, "x", protocol, drawsViews);

        application.NegotiatedProtocolVersion.Should().Be(protocol);
        (await IsHandedThePageAsync(application)).Should().Be(drawsViews);
    }

    [TheoryWhereTheViewIsBuilt]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_newest_first_request_on_a_connection_replaces_what_an_earlier_one_declared(bool newestDrawsViews)
    {
        await using var server = await ServerHoldingAPageAsync();
        var earlier = await ConnectedAsync(server, "x", DeclaresWhenConnecting, !newestDrawsViews);
        var newest = await ConnectedAsync(server, "x", DeclaresWhenConnecting, newestDrawsViews);

        (await IsHandedThePageAsync(newest)).Should().Be(newestDrawsViews);
        (await IsHandedThePageAsync(earlier)).Should().Be(newestDrawsViews);
    }

    [FactWhereTheViewIsBuilt]
    public async Task What_one_connection_declared_does_not_reach_another()
    {
        await using var server = await ServerHoldingAPageAsync();
        var drawing = await ConnectedAsync(server, "x", DeclaresWhenConnecting, drawsViews: true);
        var reading = await ConnectedAsync(server, "y", DeclaresWhenConnecting, drawsViews: false);

        (await IsHandedThePageAsync(reading)).Should().BeFalse();
        (await IsHandedThePageAsync(drawing)).Should().BeTrue();
    }

    [FactWhereTheViewIsBuilt]
    public async Task A_request_that_carries_its_own_declaration_is_not_answered_from_an_earlier_one()
    {
        await using var server = await ServerHoldingAPageAsync();
        var drawing = await ConnectedAsync(server, "x", DeclaresWhenConnecting, drawsViews: true);
        var declaringNothing = await ConnectedAsync(server, "x", DeclaresInEachRequest, drawsViews: false);

        (await IsHandedThePageAsync(declaringNothing)).Should().BeFalse();
        (await IsHandedThePageAsync(drawing)).Should().BeTrue();
    }
}
