using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Metabolism.Configuration;
using vos.Service.Metabolism.Models;
using vos.Service.Metabolism.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Metabolism.Tests;

public class LongWaitTests
{
    private const double SecondsPerDay = 86400;

    private const decimal MoreSecondsThanATimeSpanHolds = 1_000_000_000_000_000m;

    private static readonly DateTime Now = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly ClockThatPassesEachWait _clock = new(Now);
    private readonly CapturingLogger<Services.Metabolism> _log = new();

    private Services.Metabolism Engine()
    {
        var broker = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        });
        var client = new MyceliumClient(
            new PerCallHttpClientFactory(broker), NullLogger<MyceliumClient>.Instance, "http://test-mycelium",
            ResourceDirection.Consumes, new LaunchToken("fake-jwt"));
        return new Services.Metabolism(client, _log, ResourceDirection.Consumes, _clock);
    }

    private static SimulationConfig Flow(
        double startsAfterDays = 0, double delayedByDays = 0, double ticksEveryDays = 1, double endsAfterDays = 61) =>
        new("rel-1", "subject-1", "target-1", 5m, "kWh", "quantity", (decimal)(ticksEveryDays * SecondsPerDay),
            Now.AddDays(startsAfterDays), Now.AddDays(endsAfterDays), (decimal)(delayedByDays * SecondsPerDay));

    public static TheoryData<string, SimulationConfig> FlowsThatWaitSixtyDays => new()
    {
        { "startUtc", Flow(startsAfterDays: 60) },
        { "startDelaySeconds", Flow(delayedByDays: 60) },
        { "frequencySeconds", Flow(ticksEveryDays: 60, endsAfterDays: 50) },
    };

    [Theory]
    [MemberData(nameof(FlowsThatWaitSixtyDays))]
    public async Task A_wait_longer_than_a_timer_can_hold_is_waited_in_steps_of_at_most_a_day(string setting, SimulationConfig flow)
    {
        var entry = Engine().Register(flow, HeldModelToken.None);

        await Settle.ForAsync(entry.RunningTask, $"the flow waits out its {setting} and reaches its end");

        entry.Status.Should().Be("completed");
        entry.TickCount.Should().Be(1);
        _clock.Waits.Should().OnlyContain(wait => wait <= TimeSpan.FromDays(1));
        _clock.Passed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromDays(60));
    }

    [Fact]
    public async Task A_flow_that_breaks_reads_failed_with_its_reason_and_the_engine_still_stops()
    {
        var engine = Engine();
        var entry = engine.Register(Flow() with { StartDelaySeconds = MoreSecondsThanATimeSpanHolds }, HeldModelToken.None);

        await Settle.ForAsync(engine.StopAllAsync(), "the engine stops with a broken flow in it");

        entry.Status.Should().Be("failed");
        entry.LastError.Should().NotBeNullOrEmpty();
        _log.ErrorLines.Should().ContainSingle(line => line.Contains("rel-1") && line.Contains(entry.LastError!));
        engine.GetAll().Should().BeEmpty();
    }

    private sealed class ClockThatPassesEachWait(DateTime startsAt) : TimeProvider
    {
        private readonly Lock _lock = new();
        private readonly List<TimeSpan> _waits = [];

        public IReadOnlyList<TimeSpan> Waits
        {
            get { lock (_lock) return [.. _waits]; }
        }

        public TimeSpan Passed => Waits.Aggregate(TimeSpan.Zero, (sum, wait) => sum + wait);

        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(startsAt) + Passed;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (_lock) _waits.Add(dueTime);
            return new ClockThatWaitsNoTime().CreateTimer(callback, state, dueTime, period);
        }
    }
}
