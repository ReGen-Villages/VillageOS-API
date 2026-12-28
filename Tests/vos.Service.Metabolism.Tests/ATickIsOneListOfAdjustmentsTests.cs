using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using vos.Service.Metabolism.Configuration;
using vos.Service.Metabolism.Models;
using vos.Service.Metabolism.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Metabolism.Tests;

public class ATickIsOneListOfAdjustmentsTests : IAsyncLifetime
{
    private const string AdjustmentsPath = "/api/adjustments";

    private readonly ConcurrentQueue<(string Path, string Body)> _requests = new();
    private readonly List<Services.Metabolism> _engines = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var engine in _engines)
            await engine.StopAllAsync();
    }

    private Services.Metabolism Engine(
        ResourceDirection? direction = null, HttpStatusCode adjustmentsAnswer = HttpStatusCode.OK, string answer = "{}")
    {
        direction ??= ResourceDirection.Consumes;
        var broker = new MockHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            _requests.Enqueue((path, request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()));
            return new HttpResponseMessage(path == AdjustmentsPath ? adjustmentsAnswer : HttpStatusCode.OK)
            {
                Content = new StringContent(answer, Encoding.UTF8, "application/json"),
            };
        });
        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(broker, disposeHandler: false));
        var client = new MyceliumClient(
            httpFactory.Object, NullLogger<MyceliumClient>.Instance, "http://test-mycelium", direction, new LaunchToken("fake-jwt"));
        var engine = new Services.Metabolism(client, NullLogger<Services.Metabolism>.Instance, direction);
        _engines.Add(engine);
        return engine;
    }

    // An hour between ticks, so a test sees the first tick alone.
    private static SimulationConfig Flow(decimal quantity, string propertyPath = "quantity") =>
        new("rel-1", "subject-1", "target-1", "TestSubject", quantity, "kWh", propertyPath, FrequencySeconds: 3600m,
            DateTime.UtcNow.AddSeconds(-10), DateTime.UtcNow.AddHours(2));

    private static HandleRequest Handle(string quantity) =>
        new("rel-1", "subject-1", "target-1", "TestSubject", null, JsonDocument.Parse($$"""{"quantity": {{quantity}}}""").RootElement);

    [Theory]
    [InlineData("consumes", "quantity", true, "total_consumed")]
    [InlineData("produces", "quantity", false, "total_produced")]
    [InlineData("consumes", "charge_level", true, "total_consumed")]
    public async Task One_request_moves_the_target_and_the_running_total(
        string mode, string propertyPath, bool lowersTheTarget, string runningTotal)
    {
        var entry = Engine(ResourceDirection.Parse(mode)).Register(Flow(5.5m, propertyPath), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.TickCount == 1, "the flow ticks once");

        var (path, body) = _requests.Should().ContainSingle().Subject;
        path.Should().Be(AdjustmentsPath);
        var entries = JsonDocument.Parse(body).RootElement.GetProperty("entries").EnumerateArray().ToList();
        entries.Should().HaveCount(2);
        entries[0].GetProperty("thingId").GetString().Should().Be("target-1");
        entries[0].GetProperty("propertyName").GetString().Should().Be(propertyPath);
        entries[0].GetProperty("amount").GetDecimal().Should().Be(5.5m);
        entries[0].GetProperty("decrement").GetBoolean().Should().Be(lowersTheTarget);
        entries[1].GetProperty("relationshipId").GetString().Should().Be("rel-1");
        entries[1].GetProperty("propertyName").GetString().Should().Be(runningTotal);
        entries[1].GetProperty("amount").GetDecimal().Should().Be(5.5m);
        entries[1].TryGetProperty("decrement", out _).Should().BeFalse("a running total only grows");
    }

    [Fact]
    public async Task A_refused_tick_records_why_and_is_not_counted()
    {
        var entry = Engine(adjustmentsAnswer: HttpStatusCode.BadRequest, answer: """{"error":"holds 3, asked for 5","entry":0}""")
            .Register(Flow(5m), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.LastError is not null, "the refused tick records its reason");

        entry.LastError.Should().Contain("holds 3, asked for 5");
        entry.TickCount.Should().Be(0);
        _requests.Should().ContainSingle();
    }

    [Fact]
    public async Task A_flow_of_nothing_ticks_and_sends_nothing()
    {
        var entry = Engine().Register(Flow(0m), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.TickCount == 1, "a flow whose quantity is zero still ticks");

        entry.LastError.Should().BeNull();
        _requests.Should().BeEmpty("the platform refuses an amount of zero");
    }

    [Fact]
    public void A_flow_below_zero_is_refused_and_starts_nothing()
    {
        var engine = Engine();
        var processor = new HandleRequestProcessor(engine, NullLogger<HandleRequestProcessor>.Instance);

        var (entry, error) = processor.ProcessHandle(Handle("-0.5"), HeldModelToken.None);

        entry.Should().BeNull();
        error.Should().Contain("quantity must be zero or more");
        engine.GetAll().Should().BeEmpty();
    }

    [Theory]
    [InlineData("-0.5", 5)]
    [InlineData("0", 0)]
    public void An_edit_to_below_zero_is_refused_and_one_to_zero_is_kept(string asWritten, int held)
    {
        var engine = Engine();
        engine.Register(Flow(5m) with { StartUtc = DateTime.UtcNow.AddHours(1) }, HeldModelToken.None);

        engine.UpdateProperty("rel-1", "quantity", JsonDocument.Parse(asWritten).RootElement);

        engine.GetAll().Single().Config.Quantity.Should().Be(held);
    }
}
