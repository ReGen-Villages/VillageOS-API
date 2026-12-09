using FluentAssertions;
using vos.Hypha.Https;
using Xunit;

namespace vos.Hypha.Tests.Https;

public class TheResourceMetadataAddressTests
{
    [Theory]
    [InlineData("https://hypha.test", "https://hypha.test/.well-known/oauth-protected-resource")]
    [InlineData("https://hypha.test/", "https://hypha.test/.well-known/oauth-protected-resource")]
    [InlineData("https://hypha.test/mcp", "https://hypha.test/.well-known/oauth-protected-resource/mcp")]
    [InlineData("https://hypha.test/mcp/", "https://hypha.test/.well-known/oauth-protected-resource/mcp")]
    [InlineData("https://hypha.test:8443/a/mcp", "https://hypha.test:8443/.well-known/oauth-protected-resource/a/mcp")]
    public void The_well_known_part_goes_between_the_origin_and_the_path_of_the_address(string address, string expected)
    {
        HttpsServer.ResourceMetadataAddress(address).ToString().Should().Be(expected);
    }
}
