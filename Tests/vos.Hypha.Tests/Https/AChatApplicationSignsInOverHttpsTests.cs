using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;
using static vos.Hypha.Tests.Https.HttpsServerUnderTest;

namespace vos.Hypha.Tests.Https;

public class AChatApplicationSignsInOverHttpsTests
{
    private const string Initialize =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"a chat application","version":"1"}}}""";

    [Fact]
    public async Task A_request_without_a_token_is_answered_401_naming_the_metadata()
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.PostAsync(accessToken: null, Initialize);

        answer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        answer.Headers.WwwAuthenticate.Should().ContainSingle()
            .Which.Parameter.Should().Contain($"resource_metadata=\"{ResourceMetadataUrl}\"");
    }

    [Fact]
    public async Task A_token_addressed_to_another_audience_is_answered_401()
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.PostAsync(server.AccessTokenFor("x", audience: "https://another.test"), Initialize);

        answer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_token_Mycelium_did_not_sign_is_answered_401()
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.PostAsync(AccessTokenSignedBy(new MyceliumSigner(), "x"), Initialize);

        answer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_persons_sign_in_token_is_answered_401_even_when_it_names_a_connection()
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.PostAsync(
            server.TokenWith(
                new Claim(JwtRegisteredClaimNames.Sub, "a person"),
                new Claim("scope", "read write"),
                new Claim(TokenTypeClaimAsMyceliumSpellsIt, "user"),
                new Claim(ConnectionClaimAsMyceliumSpellsIt, "x")),
            Initialize);

        answer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_connections_token_that_names_no_connection_is_answered_401()
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.PostAsync(
            server.TokenWith(
                new Claim(JwtRegisteredClaimNames.Sub, "person of x"),
                new Claim("scope", "read write"),
                new Claim(TokenTypeClaimAsMyceliumSpellsIt, "connection")),
            Initialize);

        answer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_token_Mycelium_signed_for_this_server_is_let_in()
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.PostAsync(server.AccessTokenFor("x"), Initialize);

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_token_check_reads_its_keys_from_the_mycelium_address_while_the_sign_in_server_answers_nothing()
    {
        await using var server = await StartAsync(_ => "editor");

        var answer = await server.PostAsync(server.AccessTokenFor("x"), Initialize);

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Mycelium.Requests.Should().NotContain(request => request.RequestUri!.Host == new Uri(SignInServerUrl).Host);
    }

    [Fact]
    public async Task The_metadata_names_the_sign_in_server_it_is_given_with_the_scopes_read_and_write()
    {
        await using var server = await StartAsync(_ => "editor");

        using var metadata = JsonDocument.Parse(await server.Http.GetStringAsync(ResourceMetadataUrl));

        metadata.RootElement.GetProperty("resource").GetString()!.TrimEnd('/').Should().Be(HyphaUrl);
        metadata.RootElement.GetProperty("authorization_servers").EnumerateArray().Select(server => server.GetString()!.TrimEnd('/'))
            .Should().Equal(SignInServerUrl);
        metadata.RootElement.GetProperty("scopes_supported").EnumerateArray().Select(scope => scope.GetString())
            .Should().BeEquivalentTo("read", "write");
    }

    [Fact]
    public async Task The_metadata_names_the_public_form_for_a_person_who_has_no_account()
    {
        await using var server = await StartAsync(_ => "editor");

        using var metadata = JsonDocument.Parse(await server.Http.GetStringAsync(ResourceMetadataUrl));

        metadata.RootElement.GetProperty("resource_documentation").GetString().Should().Be(PublicFormUrl);
    }

    private const string AddressWithAPath = "https://hypha.test/mcp";
    private const string MetadataOfTheAddressWithAPath = "https://hypha.test/.well-known/oauth-protected-resource/mcp";

    [Fact]
    public async Task At_an_address_with_a_path_the_401_names_the_metadata_after_the_well_known_part()
    {
        await using var server = await StartAtAsync(AddressWithAPath, _ => "editor");

        var answer = await server.PostAsync(accessToken: null, Initialize);

        answer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        answer.Headers.WwwAuthenticate.Should().ContainSingle()
            .Which.Parameter.Should().Contain($"resource_metadata=\"{MetadataOfTheAddressWithAPath}\"",
                "RFC 9728 places a resource's metadata after the well-known part, so a chat application that tries that path finds it");
    }

    [Fact]
    public async Task At_an_address_with_a_path_the_metadata_is_served_after_the_well_known_part()
    {
        await using var server = await StartAtAsync(AddressWithAPath, _ => "editor");

        using var metadata = JsonDocument.Parse(await server.Http.GetStringAsync(MetadataOfTheAddressWithAPath));

        metadata.RootElement.GetProperty("resource").GetString()!.TrimEnd('/').Should().Be(AddressWithAPath);
    }
}
