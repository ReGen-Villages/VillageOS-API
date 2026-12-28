using System.Net;
using vos.Service.Metabolism.Configuration;
using vos.Service.Metabolism.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace vos.Service.Metabolism.Tests;

public class MyceliumClientTests
{
    private readonly Mock<ILogger<MyceliumClient>> _logger = new();

    private MyceliumClient CreateUnreachableClient()
    {
        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient());
        return new MyceliumClient(httpFactory.Object, _logger.Object, "http://localhost:0", ResourceDirection.Consumes);
    }

    // Each call returns a fresh HttpClient sharing the same handler, because MyceliumClient sets
    // DefaultRequestHeaders per call.
    private MyceliumClient CreateMockedClient(MockHttpMessageHandler handler)
    {
        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() =>
            new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://test-mycelium") });
        return new MyceliumClient(httpFactory.Object, _logger.Object, "http://test-mycelium",
            ResourceDirection.Consumes, launchToken: new LaunchToken("my-service-token"));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "Thing not found")]
    [InlineData(HttpStatusCode.BadRequest, "Insufficient quantity")]
    [InlineData(HttpStatusCode.InternalServerError, "Internal error")]
    public async Task MoveQuantityAsync_Refused_ThrowsWithTheReasonGiven(HttpStatusCode status, string reason)
    {
        var client = CreateMockedClient(new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(status) { Content = new StringContent(reason) }));

        var act = () => client.MoveQuantityAsync("thing-1", "quantity", "rel-1", 5.0m);

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage($"*{status}*{reason}*");
    }

    [Fact]
    public async Task GetTokenAsync_WithServiceToken_ReturnsTokenDirectly()
    {
        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient());

        var client = new MyceliumClient(httpFactory.Object, _logger.Object, "http://localhost:0", ResourceDirection.Consumes, new LaunchToken("my-service-token"));

        var token = await client.GetTokenAsync();

        token.Should().Be("my-service-token");
    }

    [Fact]
    public async Task GetTokenAsync_WithoutAServiceToken_AnswersNothing()
    {
        var client = CreateUnreachableClient();

        var token = await client.GetTokenAsync();

        token.Should().BeNull("no key and no token was provided, so there is nothing to present");
    }

    [Fact]
    public async Task MoveQuantityAsync_WithServiceToken_SkipsTokenEndpoint()
    {
        var mock = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var client = CreateMockedClient(mock);

        await client.MoveQuantityAsync("thing-1", "quantity", "rel-1", 5.0m);

        var request = mock.Requests.Should().ContainSingle().Subject;
        request.RequestUri!.AbsolutePath.Should().Be("/api/adjustments");
        request.Headers.Authorization!.Parameter.Should().Be("my-service-token");
    }
}
