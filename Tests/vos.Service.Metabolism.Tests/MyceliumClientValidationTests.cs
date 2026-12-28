using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using vos.Service.Metabolism.Configuration;
using vos.Service.Metabolism.Services;
using vos.Service.Shared.Contracts.Validation;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Metabolism.Tests;

// The policy for a body that breaks its schema follows the build configuration, so the tests set it on a
// thin subclass and both paths run in every build.
public class MyceliumClientValidationTests
{
    private const string AdjustmentsSchemaId = "https://villageos/contracts/adjustments-request.schema.json";

    private static readonly object BodyWithAKeyTheSchemaDoesNotName = new
    {
        entries = new[] { new { thingId = "thing-1", propertyName = "quantity", amount = 5m, decrements = true } },
    };

    [Theory]
    [InlineData("consumes")]
    [InlineData("produces")]
    public async Task MoveQuantityAsync_ValidPayload_ThrowMode_Posts(string mode)
    {
        var (client, mock) = CreateTestClient(SchemaViolationMode.Throw, direction: ResourceDirection.Parse(mode));

        await client.MoveQuantityAsync("thing-1", "quantity", "rel-1", 5.0m);

        mock.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task MoveQuantityAsync_InvalidPayload_ThrowMode_ThrowsAndDoesNotPost()
    {
        var (client, mock) = CreateTestClient(SchemaViolationMode.Throw, BodyWithAKeyTheSchemaDoesNotName);

        var act = () => client.MoveQuantityAsync("thing-1", "quantity", "rel-1", 5.0m);

        var refusal = (await act.Should().ThrowAsync<ContractValidationException>()).Which;
        refusal.Message.Should().Contain(AdjustmentsSchemaId);
        mock.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task MoveQuantityAsync_InvalidPayload_LogMode_LogsAndStillPosts()
    {
        var logger = new RecordingLogger<MyceliumClient>();
        var (client, mock) = CreateTestClient(SchemaViolationMode.Log, BodyWithAKeyTheSchemaDoesNotName, logger: logger);

        await client.MoveQuantityAsync("thing-1", "quantity", "rel-1", 5.0m);

        logger.Warnings.Should().ContainSingle().Which.Should().Contain(AdjustmentsSchemaId);
        mock.Requests.Should().ContainSingle();
    }

    private static (TestableMetabolismMyceliumClient client, MockHttpMessageHandler mock) CreateTestClient(
        SchemaViolationMode mode, object? body = null, ResourceDirection? direction = null, ILogger<MyceliumClient>? logger = null)
    {
        var mock = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));

        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() =>
            new HttpClient(mock, disposeHandler: false) { BaseAddress = new Uri("http://test-mycelium") });

        var client = new TestableMetabolismMyceliumClient(
            httpFactory.Object, logger ?? new Mock<ILogger<MyceliumClient>>().Object, "http://test-mycelium",
            direction ?? ResourceDirection.Consumes)
        {
            ViolationModeForTests = mode,
            Body = body,
        };
        return (client, mock);
    }

    private sealed class TestableMetabolismMyceliumClient : MyceliumClient
    {
        public TestableMetabolismMyceliumClient(IHttpClientFactory http, ILogger<MyceliumClient> log, string myceliumUrl, ResourceDirection direction)
            : base(http, log, myceliumUrl, direction, launchToken: new LaunchToken("fake-jwt")) { }

        public SchemaViolationMode? ViolationModeForTests { get; set; }
        public object? Body { get; set; }

        protected override SchemaViolationMode OutboundViolationMode =>
            ViolationModeForTests ?? base.OutboundViolationMode;

        protected override object BuildAdjustmentsPayload(string targetId, string propertyPath, string relationshipId, decimal amount) =>
            Body ?? base.BuildAdjustmentsPayload(targetId, propertyPath, relationshipId, amount);
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public readonly List<string> Warnings = new();
        IDisposable? ILogger.BeginScope<TState>(TState state) => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> formatter)
        {
            if (level == LogLevel.Warning) Warnings.Add(formatter(state, ex));
        }
    }
}
