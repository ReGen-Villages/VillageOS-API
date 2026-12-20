using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using vos.Service.Shared.Subscriptions;
using vos.Service.Tributary.Services;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Tributary.Tests;

public sealed class ProviderBudgetLedgerTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan PlentyOfTime = TimeSpan.FromSeconds(28);
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(0.8);
    private static readonly ProviderBudget OneASecond = new(Guid.NewGuid(), "OneASecond", 1, TimeSpan.FromSeconds(1), Margin);
    private static readonly ProviderBudget TwoADay = new(Guid.NewGuid(), "TwoADay", 2, TimeSpan.FromDays(1), Margin);

    private readonly string _folder = Directory.CreateTempSubdirectory("tributary-request-budgets-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private sealed class ClockThatSignalsEachWait(DateTimeOffset start) : FakeTimeProvider(start)
    {
        private readonly TaskCompletionSource<TimeSpan> _waited = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<TimeSpan> Waited => _waited.Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            _waited.TrySetResult(dueTime);
            return timer;
        }
    }

    private ProviderBudgetLedger Ledger(TimeProvider clock) => new(_folder, clock);

    private static Task<BudgetTurn> AskAsync(
        ProviderBudgetLedger ledger, ProviderBudget[] budgets, TimeSpan mostWait, CancellationToken cancellationToken = default) =>
        ledger.TakeAsync(budgets, CallTimeout, mostWait, cancellationToken);

    private static async Task CallAnsweredAtOnceAsync(ProviderBudgetLedger ledger, params ProviderBudget[] budgets)
    {
        using var turn = await AskAsync(ledger, budgets, PlentyOfTime);
        turn.Taken.Should().BeTrue();
    }

    [Fact]
    public async Task A_call_inside_every_budget_goes_at_once()
    {
        var ledger = Ledger(new FakeTimeProvider(Start));

        using var turn = await AskAsync(ledger, [OneASecond, TwoADay], TimeSpan.Zero);

        turn.Taken.Should().BeTrue();
    }

    [Fact]
    public async Task A_second_call_inside_the_window_waits_for_its_turn_when_it_comes_inside_the_longest_wait()
    {
        var clock = new ClockThatSignalsEachWait(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, OneASecond);

        var second = AskAsync(ledger, [OneASecond], PlentyOfTime);
        await Settle.ForAsync(clock.Waited, "the second call to wait for its turn");

        (await clock.Waited).Should().Be(TimeSpan.FromSeconds(1.8), "calls start the window and the margin apart");
        second.IsCompleted.Should().BeFalse();
        clock.Advance(TimeSpan.FromSeconds(1.8));
        await Settle.ForAsync(second, "the second call to go once its turn has come");
        (await second).Taken.Should().BeTrue();
    }

    [Fact]
    public async Task A_call_whose_turn_comes_past_the_longest_wait_is_told_the_wait_in_whole_seconds_and_is_not_counted()
    {
        var clock = new FakeTimeProvider(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, OneASecond);
        clock.Advance(TimeSpan.FromMilliseconds(250));

        var refused = await AskAsync(ledger, [OneASecond], TimeSpan.FromMilliseconds(500));
        clock.Advance(TimeSpan.FromMilliseconds(1550));
        var afterTheWait = await AskAsync(ledger, [OneASecond], TimeSpan.Zero);

        refused.Taken.Should().BeFalse();
        refused.TryAgainAfter.Should().Be(TimeSpan.FromSeconds(2));
        afterTheWait.Taken.Should().BeTrue("the refused call is not counted");
    }

    [Fact]
    public async Task The_call_past_a_days_count_waits_for_the_oldest_call_to_leave_the_window()
    {
        var clock = new FakeTimeProvider(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, TwoADay);
        clock.Advance(TimeSpan.FromHours(1));
        await CallAnsweredAtOnceAsync(ledger, TwoADay);

        var third = await AskAsync(ledger, [TwoADay], PlentyOfTime);

        third.Taken.Should().BeFalse();
        third.TryAgainAfter.Should().Be(TimeSpan.FromHours(23) + TimeSpan.FromSeconds(1), "23 h and the margin, in whole seconds");
    }

    [Fact]
    public async Task A_call_with_room_in_its_budget_still_goes_after_one_that_asked_before_it()
    {
        var threeADay = new ProviderBudget(Guid.NewGuid(), "ThreeADay", 3, TimeSpan.FromDays(1), Margin);
        var clock = new ClockThatSignalsEachWait(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, OneASecond, threeADay);
        var waiting = AskAsync(ledger, [OneASecond, threeADay], PlentyOfTime);
        await Settle.ForAsync(clock.Waited, "the second call to wait for its turn");

        var after = await AskAsync(ledger, [threeADay], TimeSpan.Zero);

        after.Taken.Should().BeFalse("the call before it on the same budget has not gone yet");
        clock.Advance(TimeSpan.FromSeconds(2));
        await Settle.ForAsync(waiting, "the second call to go");
    }

    [Fact]
    public async Task Two_registrations_reaching_one_budget_share_its_count()
    {
        var ledger = Ledger(new FakeTimeProvider(Start));
        var readAgain = OneASecond with { Name = "read through another registration" };
        await CallAnsweredAtOnceAsync(ledger, OneASecond);

        var second = await AskAsync(ledger, [readAgain], TimeSpan.Zero);

        second.Taken.Should().BeFalse();
    }

    [Fact]
    public async Task A_waiter_cancelled_before_its_turn_holds_no_place()
    {
        var clock = new ClockThatSignalsEachWait(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, TwoADay);
        await CallAnsweredAtOnceAsync(ledger, OneASecond);
        using var cancel = new CancellationTokenSource();

        var waiting = AskAsync(ledger, [OneASecond, TwoADay], PlentyOfTime, cancel.Token);
        await Settle.ForAsync(clock.Waited, "the call to wait for its turn");
        await cancel.CancelAsync();
        var cancelled = async () => await waiting;
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        clock.Advance(TimeSpan.FromSeconds(1));

        (await AskAsync(ledger, [TwoADay], TimeSpan.Zero)).Taken
            .Should().BeTrue("the cancelled call is not in the day's count");
    }

    [Fact]
    public async Task A_restart_keeps_a_long_windows_count_and_drops_calls_older_than_the_window()
    {
        var clock = new FakeTimeProvider(Start);
        await CallAnsweredAtOnceAsync(Ledger(clock), TwoADay);
        clock.Advance(TimeSpan.FromHours(23));
        await CallAnsweredAtOnceAsync(Ledger(clock), TwoADay);

        var beforeTheFirstLeaves = await AskAsync(Ledger(clock), [TwoADay], TimeSpan.Zero);
        clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        var afterTheFirstLeaves = await AskAsync(Ledger(clock), [TwoADay], TimeSpan.Zero);

        beforeTheFirstLeaves.Taken.Should().BeFalse("a new ledger on the same folder reads the day's two calls");
        afterTheFirstLeaves.Taken.Should().BeTrue("the first call has left the day");
        JsonSerializer.Deserialize<long[]>(File.ReadAllBytes(Path.Combine(_folder, TwoADay.Id + ".json")))
            .Should().HaveCount(2, "a kept window holds only the calls inside it");
    }

    [Fact]
    public async Task A_short_window_is_kept_in_memory_only()
    {
        await CallAnsweredAtOnceAsync(Ledger(new FakeTimeProvider(Start)), OneASecond);

        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
    }
}
