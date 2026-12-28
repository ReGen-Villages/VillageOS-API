using System.Net;
using FluentAssertions;
using Xunit;
using static vos.Hypha.Tests.Https.HttpsServerUnderTest;

namespace vos.Hypha.Tests.Https;

public class AReadOnlyConnectionIsNotOfferedWritingToolsTests
{
    private static readonly Dictionary<string, object?> ToReservoir = new() { ["name"] = "Reservoir" };

    [Fact]
    public async Task A_read_only_connection_is_listed_its_reading_tools_and_no_writing_tool()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));
        var reading = await server.ConnectAsync(server.AccessTokenFor("x", scope: "read"));
        var writing = await server.ConnectAsync(server.AccessTokenFor("y", scope: "read write"));

        (await reading.ListToolsAsync()).Select(tool => tool.Name).Should().Contain("read_a_thing").And.NotContain("rename_a_thing");
        (await writing.ListToolsAsync()).Select(tool => tool.Name).Should().Contain("read_a_thing").And.Contain("rename_a_thing");
    }

    [Fact]
    public async Task A_read_only_connection_allowed_again_to_write_is_listed_its_writing_tools_at_once()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));
        var reading = await server.ConnectAsync(server.AccessTokenFor("x", scope: "read"));
        (await reading.ListToolsAsync()).Select(tool => tool.Name).Should().NotContain("rename_a_thing");

        var allowedAgain = await server.ConnectAsync(server.AccessTokenFor("x", scope: "read write"));

        (await allowedAgain.ListToolsAsync()).Select(tool => tool.Name).Should().Contain("rename_a_thing");
    }

    [Fact]
    public async Task A_writing_tool_called_on_a_read_only_connection_is_answered_403_insufficient_scope_and_nothing_is_written()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));

        var answer = await server.PostAsync(server.AccessTokenFor("x", scope: "read"), CallOf("rename_a_thing"));

        answer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var challenge = answer.Headers.WwwAuthenticate.Should().ContainSingle().Subject;
        challenge.Scheme.Should().Be("Bearer");
        challenge.Parameter.Should().Contain("error=\"insufficient_scope\"").And.Contain("scope=\"write\"");
        server.Mycelium.Requests.Should().NotContain(request => request.Method == HttpMethod.Put);
    }

    [Fact]
    public async Task A_body_that_is_not_JSON_on_a_read_only_connection_goes_on_to_the_protocol_handler_and_is_answered_400_not_403()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));

        var answer = await server.PostAsync(server.AccessTokenFor("x", scope: "read"), "this is not JSON");

        answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await answer.Content.ReadAsStringAsync()).Should().Contain("did not contain a valid JSON-RPC message");
    }

    [Fact]
    public async Task A_reading_tool_on_a_read_only_connection_and_a_writing_tool_on_a_read_and_write_connection_are_answered()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));
        var reading = await server.ConnectAsync(server.AccessTokenFor("x", scope: "read"));
        var writing = await server.ConnectAsync(server.AccessTokenFor("y", scope: "read write"));

        (await reading.CallToolAsync("read_a_thing")).IsError.Should().NotBe(true);
        (await writing.CallToolAsync("rename_a_thing", ToReservoir)).IsError.Should().NotBe(true);
    }
}
