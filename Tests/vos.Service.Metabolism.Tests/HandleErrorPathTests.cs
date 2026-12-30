using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace vos.Service.Metabolism.Tests;

public class HandleErrorPathTests : IAsyncLifetime
{
    private readonly MetabolismWebApplicationFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();

    public Task DisposeAsync() => _factory.DisposeAsync();

    private static object Handle(object properties) => new
    {
        relationshipId = Guid.NewGuid().ToString(),
        subjectId = Guid.NewGuid().ToString(),
        targetId = Guid.NewGuid().ToString(),
        properties,
    };

    [Theory]
    [InlineData("startUtc")]
    [InlineData("endUtc")]
    public async Task Handle_ADateThatCannotBeRead_IsRefusedByNameAndStartsNothing(string property)
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/handle", Handle(new Dictionary<string, string> { [property] = "not a date" }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString()
            .Should().Contain(property).And.Contain("not a date");
        (await client.GetFromJsonAsync<JsonElement[]>("/simulations")).Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_AFaultWhileTheSimulationIsRegistered_Returns500()
    {
        using var client = _factory.CreateClient();
        _factory.Services.GetRequiredService<Services.Metabolism>().RelationshipRegistered +=
            _ => throw new InvalidOperationException("the subscription is broken");

        var response = await client.PostAsJsonAsync("/handle", Handle(new { quantity = 1 }));

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }
}
