using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using vos.Tests.Shared;
using Xunit;
using static vos.Hypha.Tests.Https.HttpsServerUnderTest;

namespace vos.Hypha.Tests.Https;

public class EachConnectionIsAnsweredThroughItsOwnClientTests
{
    private static readonly Dictionary<string, object?> ToReservoir = new() { ["name"] = "Reservoir" };

    [Fact]
    public async Task Each_connections_call_goes_out_with_the_token_exchanged_for_that_connection()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));
        var x = await server.ConnectAsync(server.AccessTokenFor("x"));
        var y = await server.ConnectAsync(server.AccessTokenFor("y"));

        await x.CallToolAsync("read_a_thing");
        await y.CallToolAsync("read_a_thing");
        await x.CallToolAsync("read_a_thing");

        server.BearersSentTo(ToolsForTwoPeople.ThingPath)
            .Should().Equal(server.ExchangedTokenFor("x"), server.ExchangedTokenFor("y"), server.ExchangedTokenFor("x"));
    }

    [Fact]
    public async Task A_platform_tool_reads_the_models_through_the_connections_own_client()
    {
        await using var server = await StartAsync(_ => "editor");
        var x = await server.ConnectAsync(server.AccessTokenFor("x"));

        (await x.CallToolAsync("list_models")).IsError.Should().NotBe(true);

        server.BearersSentTo("/api/models").Should().NotBeEmpty()
            .And.OnlyContain(token => token == server.ExchangedTokenFor("x"));
    }

    [Fact]
    public async Task Each_connection_exchanges_its_own_access_token_once_and_its_held_client_never_answers_for_another()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));
        var xToken = server.AccessTokenFor("x");
        var yToken = server.AccessTokenFor("y");
        var x = await server.ConnectAsync(xToken);
        var y = await server.ConnectAsync(yToken);

        await x.CallToolAsync("read_a_thing");
        await y.CallToolAsync("read_a_thing");
        await x.CallToolAsync("read_a_thing");
        await y.CallToolAsync("read_a_thing");

        server.TokenRequests.Select(asked => asked.Fields.GetValueOrDefault("subject_token")).Should().Equal(xToken, yToken);
        server.TokenRequests.Should().OnlyContain(asked =>
            asked.Fields["grant_type"] == TokenRoute.TokenExchangeGrant && asked.Secret == ApiKey);
    }

    [Fact]
    public async Task A_prompt_is_listed_from_the_asking_connections_role_and_never_from_another()
    {
        await using var server = await StartAsync(
            connection => connection == "x" ? "editor" : "viewer",
            services => services.RemoveAll<IPromptSource>().AddSingleton<IPromptSource, APromptForAnEditor>());
        var y = await server.ConnectAsync(server.AccessTokenFor("y"));
        var x = await server.ConnectAsync(server.AccessTokenFor("x"));

        (await y.ListPromptsAsync()).Select(prompt => prompt.Name).Should().NotContain("review_changes", "y's person is a viewer");
        (await x.ListPromptsAsync()).Select(prompt => prompt.Name).Should().Contain("review_changes");
        (await y.ListPromptsAsync()).Select(prompt => prompt.Name).Should().NotContain("review_changes", "x's caller is held for x alone");
    }

    [Fact]
    public async Task A_change_is_reported_through_the_persons_client_and_nothing_goes_out_under_Hyphas_own_key()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));
        var x = await server.ConnectAsync(server.AccessTokenFor("x"));

        (await x.CallToolAsync("rename_a_thing", ToReservoir)).IsError.Should().NotBe(true);

        server.BearersSentTo("/api/operator-activity").Should().Equal(server.ExchangedTokenFor("x"));
        server.Mycelium.Requests
            .Where(request => request.RequestUri!.AbsolutePath.StartsWith("/api/"))
            .Should().OnlyContain(request => request.Headers.Authorization!.Parameter == server.ExchangedTokenFor("x"));
        server.TokenRequests.Should().NotContain(asked => asked.Fields["grant_type"] == TokenRoute.ClientCredentialsGrant);
        server.Services.GetService<ActivityReport>().Should().BeNull("no report may go out under the server's own key");
    }

    [Fact]
    public async Task No_token_appears_in_a_log_line()
    {
        await using var server = await StartAsync(_ => "editor", null, typeof(ToolsForTwoPeople));
        var xToken = server.AccessTokenFor("x");
        var refused = server.AccessTokenFor("y", audience: "https://another.test");
        var x = await server.ConnectAsync(xToken);

        await x.CallToolAsync("rename_a_thing", ToReservoir);
        await server.PostAsync(refused, CallOf("read_a_thing"));

        var secrets = new[] { xToken, refused, server.ExchangedTokenFor("x"), ApiKey }
            .SelectMany(secret => secret.Split('.').Where(part => part.Length > 20))
            .ToList();
        server.Logged.Should().NotBeEmpty();
        server.Logged.Should().NotContain(line => secrets.Any(line.Contains));
    }

    private sealed class APromptForAnEditor : IPromptSource
    {
        public Task<IReadOnlyList<Prompt>> ListAsync(Caller caller, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Prompt>>(caller.Role == "editor" ? [new Prompt { Name = "review_changes" }] : []);

        public Task<GetPromptResult?> GetAsync(Caller caller, GetPromptRequestParams asked, CancellationToken cancellationToken) =>
            Task.FromResult<GetPromptResult?>(null);
    }
}
