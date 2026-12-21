using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Xunit;
using static vos.Hypha.Tests.Https.HttpsServerUnderTest;

namespace vos.Hypha.Tests.Https;

public class TheSchemeTheTunnelForwardsTests
{
    private const string MetadataPath = "/.well-known/oauth-protected-resource";

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public async Task The_metadata_is_answered_over_plain_http_from_the_tunnel_when_it_forwards_https(string tunnel)
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.AskOverPlainHttpAsync(MetadataPath, IPAddress.Parse(tunnel), "https");

        answer.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task A_forwarded_scheme_from_an_address_other_than_this_machine_is_not_believed()
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.AskOverPlainHttpAsync(MetadataPath, IPAddress.Parse("203.0.113.7"), "https");

        answer.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }
}
