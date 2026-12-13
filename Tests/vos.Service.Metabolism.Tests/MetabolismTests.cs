using System.Text.Json;
using vos.Service.Metabolism.Models;
using vos.Service.Metabolism.Configuration;
using vos.Service.Metabolism.Services;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;
using vos.Tests.Shared;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace vos.Service.Metabolism.Tests;

public class MetabolismTests : IAsyncLifetime
{
    private readonly Services.Metabolism _engine;

    // A registered simulation keeps ticking for the rest of the test session unless it is stopped,
    // so every engine a test builds is stopped when that test ends. Left running they compete with
    // the tests that come after them for the same machine.
    private readonly List<Services.Metabolism> _startedEngines = new();

    public MetabolismTests()
    {
        // MyceliumClient needs IHttpClientFactory — mock it so simulation ticks fail harmlessly
        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient());
        var myceliumLogger = new Mock<ILogger<MyceliumClient>>();
        var myceliumClient = new MyceliumClient(httpFactory.Object, myceliumLogger.Object, "http://localhost:0", ResourceDirection.Consumes);

        var engineLogger = new Mock<ILogger<Services.Metabolism>>();
        _engine = new Services.Metabolism(myceliumClient, engineLogger.Object, ResourceDirection.Consumes);
        _startedEngines.Add(_engine);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var engine in _startedEngines)
            await engine.StopAllAsync();
    }

    private SimulationConfig MakeConfig(string relId = "rel-1", decimal quantity = 5.0m, int freqSeconds = 60) =>
        new(relId, "subject-1", "target-1", "TestSubject", quantity, "kWh", "quantity", freqSeconds,
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2)); // future start so loop just waits

    [Fact]
    public void UpdateProperty_Quantity_UpdatesConfig()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        _engine.UpdateProperty("rel-1", "quantity", 10.0m);

        var sim = _engine.GetAll().First();
        sim.Config.Quantity.Should().Be(10.0m);
    }

    // A string-valued property reaches Convert.ToDecimal as a string, which reads the machine's
    // regional format. The value comes off the model, so the dot is always a decimal point.
    [Fact]
    public void UpdateProperty_StringQuantity_ReadsTheDotAsADecimalPointWhateverTheRegionalFormat()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        var quantity = TestCulture.In(TestCulture.CommaDecimal, () =>
        {
            _engine.UpdateProperty("rel-1", "quantity", "10.5");
            return _engine.GetAll().First().Config.Quantity;
        });

        quantity.Should().Be(10.5m);
    }

    [Fact]
    public void UpdateProperty_FrequencySeconds_UpdatesConfig()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        _engine.UpdateProperty("rel-1", "frequencySeconds", 30);

        var sim = _engine.GetAll().First();
        sim.Config.FrequencySeconds.Should().Be(30);
    }

    [Fact]
    public void UpdateProperty_Unit_UpdatesConfig()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        _engine.UpdateProperty("rel-1", "unit", "litres");

        var sim = _engine.GetAll().First();
        sim.Config.Unit.Should().Be("litres");
    }

    [Fact]
    public void UpdateProperty_PropertyPath_UpdatesConfig()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        _engine.UpdateProperty("rel-1", "propertyPath", "daily_water_litres");

        var sim = _engine.GetAll().First();
        sim.Config.PropertyPath.Should().Be("daily_water_litres");
    }

    [Fact]
    public void UpdateProperty_UnknownProperty_DoesNotRestart()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        _engine.UpdateProperty("rel-1", "total_consumed", 999.0m);

        var sim = _engine.GetAll().First();
        sim.Config.Quantity.Should().Be(5.0m);
    }

    [Fact]
    public void UpdateProperty_UnknownRelationship_DoesNothing()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        // Should not throw
        _engine.UpdateProperty("nonexistent", "quantity", 10.0m);

        _engine.GetAll().Should().HaveCount(1);
    }

    [Fact]
    public void UpdateProperty_JsonElement_Double_UpdatesQuantity()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        var json = JsonDocument.Parse("10.5").RootElement;
        _engine.UpdateProperty("rel-1", "quantity", json);

        _engine.GetAll().First().Config.Quantity.Should().Be(10.5m);
    }

    [Fact]
    public void UpdateProperty_JsonElement_Int_UpdatesFrequency()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        var json = JsonDocument.Parse("15").RootElement;
        _engine.UpdateProperty("rel-1", "frequencySeconds", json);

        _engine.GetAll().First().Config.FrequencySeconds.Should().Be(15);
    }

    [Fact]
    public void UpdateProperty_JsonElement_String_UpdatesUnit()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        var json = JsonDocument.Parse("\"litres\"").RootElement;
        _engine.UpdateProperty("rel-1", "unit", json);

        _engine.GetAll().First().Config.Unit.Should().Be("litres");
    }

    [Fact]
    public void UpdateProperty_JsonElement_InvalidType_DoesNotCrash()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        var json = JsonDocument.Parse("\"not_a_number\"").RootElement;
        _engine.UpdateProperty("rel-1", "quantity", json);

        // Should remain unchanged — conversion fails gracefully
        _engine.GetAll().First().Config.Quantity.Should().Be(5.0m);
    }

    [Fact]
    public void Register_SameRelationship_CancelsOldSimulation()
    {
        var entry1 = _engine.Register(MakeConfig(), HeldModelToken.None);
        entry1.Status.Should().Be("waiting"); // future start

        _engine.Register(MakeConfig(quantity: 20.0m), HeldModelToken.None);

        _engine.GetAll().Should().HaveCount(1);
        _engine.GetAll().First().Config.Quantity.Should().Be(20.0m);
        entry1.Cts.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public void UpdateProperty_StartDelaySeconds_UpdatesConfig()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        _engine.UpdateProperty("rel-1", "startDelaySeconds", 30.0m);

        var sim = _engine.GetAll().First();
        sim.Config.StartDelaySeconds.Should().Be(30.0m);
    }

    [Fact]
    public void UpdateProperty_JsonElement_Decimal_UpdatesStartDelaySeconds()
    {
        _engine.Register(MakeConfig(), HeldModelToken.None);

        var json = JsonDocument.Parse("10.5").RootElement;
        _engine.UpdateProperty("rel-1", "startDelaySeconds", json);

        _engine.GetAll().First().Config.StartDelaySeconds.Should().Be(10.5m);
    }

    [Fact]
    public async Task UpdateProperty_ConcurrentQuantityAndFrequency_BothApplied()
    {
        _engine.Register(MakeConfig(quantity: 1.0m, freqSeconds: 60), HeldModelToken.None);

        // Two change-stream callbacks at once, on pool threads.
        var barrier = new Barrier(2);
        var t1 = Task.Run(() => { barrier.SignalAndWait(); _engine.UpdateProperty("rel-1", "quantity", 3.0m); });
        var t2 = Task.Run(() => { barrier.SignalAndWait(); _engine.UpdateProperty("rel-1", "frequencySeconds", 5); });
        await Task.WhenAll(t1, t2);

        var config = _engine.GetAll().First().Config;
        config.Quantity.Should().Be(3.0m);
        config.FrequencySeconds.Should().Be(5);
    }

    // Create a Metabolism engine whose MyceliumClient is backed by a MockHttpMessageHandler
    // so that ApplyQuantityAsync and IncrementRelationshipPropertyAsync succeed.
    private Services.Metabolism CreateEngineWithMockedMycelium(
        Func<HttpRequestMessage, HttpResponseMessage>? apiResponder = null,
        ResourceDirection? direction = null,
        ILogger<Services.Metabolism>? engineLogger = null)
    {
        direction ??= ResourceDirection.Consumes;

        apiResponder ??= _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("{\"newValue\":1}", System.Text.Encoding.UTF8, "application/json")
        };

        var mock = new MockHttpMessageHandler(apiResponder);

        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() =>
            new HttpClient(mock, disposeHandler: false) { BaseAddress = new Uri("http://test-mycelium") });

        var myceliumLogger = new Mock<ILogger<MyceliumClient>>();
        var myceliumClient = new MyceliumClient(httpFactory.Object, myceliumLogger.Object, "http://test-mycelium", direction, launchToken: new LaunchToken("fake-jwt"));

        engineLogger ??= new Mock<ILogger<Services.Metabolism>>().Object;
        var engine = new Services.Metabolism(myceliumClient, engineLogger, direction);
        _startedEngines.Add(engine);
        return engine;
    }

    // Holds a simulation at the line that announces it is active, which the loop writes before it
    // first asks whether it should go on. A stop sent during the hold is therefore one the loop
    // finds for itself, rather than one that interrupts a wait.
    private sealed class HoldAtTheActiveAnnouncement : ILogger<Services.Metabolism>, IDisposable
    {
        private readonly ManualResetEventSlim _released = new();
        private volatile bool _isHolding;

        public bool IsHolding => _isHolding;

        public void Release() => _released.Set();

        public void Dispose() => Release();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!formatter(state, exception).Contains(": active")) return;
            _isHolding = true;
            _released.Wait();
        }
    }

    // An hour, because a test thread has resumed more than ten seconds late on a busy build agent,
    // and a delay it can outlast lets the simulation start ticking under a test that says it has not.
    private const decimal AStartDelayNoTestOutlasts = 3600m;

    private static SimulationConfig MakePastConfig(
        string relId = "rel-1",
        decimal quantity = 5.0m,
        int freqSeconds = 60,
        DateTime? endUtc = null,
        decimal startDelaySeconds = 0m) =>
        new(relId, "subject-1", "target-1", "TestSubject", quantity, "kWh", "quantity", freqSeconds,
            DateTime.UtcNow.AddSeconds(-10), // past start
            endUtc ?? DateTime.UtcNow.AddHours(1),
            startDelaySeconds);

    [Fact]
    public async Task RunSimulationLoop_PastStartTime_ActivatesImmediately()
    {
        var engine = CreateEngineWithMockedMycelium();
        var entry = engine.Register(MakePastConfig(), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.Status == "active",
            "a simulation whose start time has already passed activates once its stagger delay ends");
    }

    // The running total a tick writes was chosen by comparing the launch word
    // against a literal, so a misspelling recorded consumption as production and nothing failed.
    [Theory]
    [InlineData("consumes", "total_consumed", "decrements")]
    [InlineData("produces", "total_produced", "increments")]
    public async Task RunSimulationLoop_WritesTheRunningTotalAndPoolCallItsDirectionNames(
        string launchArgument, string expectedTrackingProperty, string expectedPoolAction)
    {
        var paths = new System.Collections.Concurrent.ConcurrentBag<string>();
        var engine = CreateEngineWithMockedMycelium(
            req =>
            {
                paths.Add(req.RequestUri!.AbsolutePath);
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"newValue\":1}", System.Text.Encoding.UTF8, "application/json")
                };
            },
            ResourceDirection.Parse(launchArgument));

        engine.Register(MakePastConfig(freqSeconds: 1), HeldModelToken.None);

        // The running total is written last in a tick, so once it arrives the pool call already has.
        var trackingPath = $"/api/relationships/rel-1/properties/{expectedTrackingProperty}/increments";
        await Settle.UntilAsync(() => paths.Contains(trackingPath),
            $"a tick writes the running total to {trackingPath}");

        paths.Should().Contain($"/api/things/target-1/properties/quantity/{expectedPoolAction}");
    }

    [Fact]
    public async Task RunSimulationLoop_ExecutesTick_IncrementsTickCount()
    {
        var engine = CreateEngineWithMockedMycelium();
        var entry = engine.Register(MakePastConfig(freqSeconds: 1), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.TickCount > 0 && entry.LastTickUtc is not null,
            "the loop runs its first tick and stamps when it ran");
    }

    // A restart ticks at once, so restarting for a value already held would apply the quantity one extra time.
    [Theory]
    [InlineData("quantity", "5.0")]
    [InlineData("frequencySeconds", "60")]
    [InlineData("unit", "\"kWh\"")]
    [InlineData("propertyPath", "\"quantity\"")]
    [InlineData("startDelaySeconds", "0")]
    public void A_value_already_held_leaves_the_simulation_running(string property, string asWritten)
    {
        var running = _engine.Register(MakeConfig(), HeldModelToken.None);

        _engine.UpdateProperty("rel-1", property, JsonDocument.Parse(asWritten).RootElement);

        _engine.GetAll().Should().ContainSingle().Which.Should().BeSameAs(running);
    }

    // A property change arrives on the change stream, which carries no call's token, and restarts the loop.
    [Fact]
    public async Task Bug8006_ASimulationRestartedByAPropertyChange_KeepsTheTokenItWasGiven()
    {
        var model = Guid.NewGuid();
        var swapped = TestTokens.For(model, DateTimeOffset.UtcNow.AddHours(24));
        var exchange = new Mock<IServiceTokenExchange>();
        exchange.Setup(e => e.ExchangeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServiceTokenExchangeAnswer.IssuedAs(ModelScopedBearer.Read(swapped)));
        HeldModelToken? held = null;
        await MyceliumModelToken.ActingForAsync(TestTokens.For(model, DateTimeOffset.UtcNow.AddMinutes(5)), async () =>
            held = await HeldModelToken.SwapFromTheCallAsync(exchange.Object, NullLogger.Instance));
        var poolWrites = new System.Collections.Concurrent.ConcurrentQueue<(string Body, string? Token)>();
        var engine = CreateEngineWithMockedMycelium(request =>
        {
            if (request.RequestUri!.AbsolutePath.StartsWith("/api/things/"))
                poolWrites.Enqueue((request.Content!.ReadAsStringAsync().GetAwaiter().GetResult(),
                    request.Headers.Authorization?.Parameter));
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{\"newValue\":1}", System.Text.Encoding.UTF8, "application/json")
            };
        });
        engine.Register(MakePastConfig(quantity: 5.0m, freqSeconds: 1), held!);

        engine.UpdateProperty("rel-1", "quantity", 7.0m);

        await Settle.UntilAsync(() => poolWrites.Any(write => write.Body.Contains("\"amount\":7")),
            "the restarted simulation ticks with its new quantity");
        poolWrites.Where(write => write.Body.Contains("\"amount\":7")).Should()
            .OnlyContain(write => write.Token == swapped);
    }

    [Fact]
    public async Task RunSimulationLoop_MyceliumError_SetsLastError()
    {
        var engine = CreateEngineWithMockedMycelium(_ =>
            new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("Mycelium down", System.Text.Encoding.UTF8, "text/plain")
            });

        var entry = engine.Register(MakePastConfig(freqSeconds: 1), HeldModelToken.None);

        await Settle.UntilAsync(() => !string.IsNullOrEmpty(entry.LastError),
            "a tick whose pool call is refused records why it failed");
    }

    [Fact]
    public async Task RunSimulationLoop_Cancel_SetsStatusCancelled()
    {
        var engine = CreateEngineWithMockedMycelium();
        var entry = engine.Register(MakePastConfig(freqSeconds: 60), HeldModelToken.None);
        await Settle.UntilAsync(() => entry.Status == "active", "the simulation is running before it is cancelled");

        engine.Cancel("rel-1");

        await Settle.UntilAsync(() => entry.Status == "cancelled", "cancelling a running simulation ends its loop");
    }

    [Fact]
    public async Task RunSimulationLoop_EndUtcReached_SetsCompleted()
    {
        var engine = CreateEngineWithMockedMycelium();
        // An end time close to now, so the loop reaches it after a tick or two rather than in an hour.
        var entry = engine.Register(MakePastConfig(freqSeconds: 1, endUtc: DateTime.UtcNow.AddSeconds(2)), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.Status == "completed", "the loop stops once its end time has passed");
    }

    [Fact]
    public async Task StopAllAsync_CancelsAndAwaitsAll()
    {
        var engine = CreateEngineWithMockedMycelium();
        var entry1 = engine.Register(MakePastConfig(relId: "rel-1", freqSeconds: 60), HeldModelToken.None);
        var entry2 = engine.Register(MakePastConfig(relId: "rel-2", freqSeconds: 60), HeldModelToken.None);
        await Settle.UntilAsync(() => entry1.Status == "active" && entry2.Status == "active",
            "both simulations are running before they are stopped");

        await engine.StopAllAsync();

        entry1.Status.Should().Be("cancelled");
        entry2.Status.Should().Be("cancelled");
        engine.GetAll().Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StopAllAsync_ArrivingAsASimulationTurnsActive_ReadsCancelled(bool endTimeAlreadyPassed)
    {
        using var hold = new HoldAtTheActiveAnnouncement();
        var engine = CreateEngineWithMockedMycelium(engineLogger: hold);
        var endUtc = endTimeAlreadyPassed ? DateTime.UtcNow.AddSeconds(-1) : DateTime.UtcNow.AddHours(1);
        var entry = engine.Register(MakePastConfig(endUtc: endUtc), HeldModelToken.None);
        await Settle.UntilAsync(() => hold.IsHolding, "the simulation announces that it is active");

        var stopped = engine.StopAllAsync();
        hold.Release();
        await stopped;

        entry.Status.Should().Be("cancelled");
    }

    [Fact]
    public async Task RunSimulationLoop_WithStartDelay_SetsDelayedStatusFirst()
    {
        var engine = CreateEngineWithMockedMycelium();
        var entry = engine.Register(MakePastConfig(freqSeconds: 60, startDelaySeconds: AStartDelayNoTestOutlasts), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.Status == "delayed",
            "a start delay holds the simulation in the delayed phase instead of activating it");
    }

    [Fact]
    public async Task RunSimulationLoop_WithStartDelay_ActivatesAfterDelay()
    {
        var engine = CreateEngineWithMockedMycelium();
        var entry = engine.Register(MakePastConfig(freqSeconds: 60, startDelaySeconds: 1.0m), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.Status == "active",
            "the simulation activates once its start delay has run out");
    }

    [Fact]
    public async Task RunSimulationLoop_WithStartDelay_NoTicksDuringDelay()
    {
        var engine = CreateEngineWithMockedMycelium();
        // A one-second frequency, so a loop that ticked during its delay would be caught.
        var entry = engine.Register(MakePastConfig(freqSeconds: 1, startDelaySeconds: AStartDelayNoTestOutlasts), HeldModelToken.None);

        await Settle.UntilAsync(() => entry.Status == "delayed", "the simulation enters its start delay");

        entry.TickCount.Should().Be(0);
    }

    [Fact]
    public async Task RunSimulationLoop_WithStartDelay_CancelDuringDelay()
    {
        var engine = CreateEngineWithMockedMycelium();
        var entry = engine.Register(MakePastConfig(freqSeconds: 60, startDelaySeconds: AStartDelayNoTestOutlasts), HeldModelToken.None);
        await Settle.UntilAsync(() => entry.Status == "delayed", "the simulation is inside its start delay");

        engine.Cancel("rel-1");

        await Settle.UntilAsync(() => entry.Status == "cancelled",
            "cancelling during the start delay ends the loop before it activates");
        entry.TickCount.Should().Be(0);
    }
}
