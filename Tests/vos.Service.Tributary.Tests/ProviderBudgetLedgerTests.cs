using System.Text.Json;
using System.Threading.Channels;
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
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    private static readonly ProviderBudget OneASecond = Budget(1, OneSecond);
    private static readonly ProviderBudget TwoAMinute = Budget(2, TimeSpan.FromMinutes(1));
    private static readonly ProviderBudget OneADay = Budget(1, TimeSpan.FromDays(1));
    private static readonly ProviderBudget TwoADay = Budget(2, TimeSpan.FromDays(1));

    private readonly string _folder = Directory.CreateTempSubdirectory("tributary-request-budgets-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static ProviderBudget Budget(int count, TimeSpan window) =>
        new(Guid.NewGuid(), $"{count} in {window}", count, window, TimeSpan.FromSeconds(0.8));

    private sealed class ClockThatTellsEachWait(DateTimeOffset start) : FakeTimeProvider(start)
    {
        private readonly Channel<TimeSpan> _waits = Channel.CreateUnbounded<TimeSpan>();

        public async Task<TimeSpan> NextWaitAsync(string what)
        {
            var next = _waits.Reader.ReadAsync().AsTask();
            await Settle.ForAsync(next, what);
            return await next;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            _waits.Writer.TryWrite(dueTime);
            return timer;
        }
    }

    private ProviderBudgetLedger Ledger(TimeProvider clock) => new(_folder, clock);

    private static Task<BudgetTurn> AskAsync(
        ProviderBudgetLedger ledger, ProviderBudget[] budgets, TimeSpan mostWait, CancellationToken cancellationToken = default) =>
        ledger.TakeAsync(budgets, CallTimeout, mostWait, cancellationToken);

    private static async Task<BudgetTurn> CallUnderWayAsync(ProviderBudgetLedger ledger, params ProviderBudget[] budgets)
    {
        var turn = await AskAsync(ledger, budgets, TimeSpan.Zero);
        turn.Taken.Should().BeTrue();
        return turn;
    }

    private static async Task CallAnsweredAtOnceAsync(ProviderBudgetLedger ledger, params ProviderBudget[] budgets) =>
        (await CallUnderWayAsync(ledger, budgets)).Dispose();

    private static void ShouldBeRefusedFor(BudgetTurn turn, TimeSpan wait)
    {
        turn.Taken.Should().BeFalse();
        turn.TryAgainAfter.Should().Be(wait);
    }

    [Fact]
    public async Task A_call_inside_every_budget_goes_at_once()
    {
        var ledger = Ledger(new FakeTimeProvider(Start));

        using var turn = await AskAsync(ledger, [OneASecond, TwoADay], TimeSpan.Zero);

        turn.Taken.Should().BeTrue();
    }

    [Fact]
    public async Task The_space_between_two_calls_is_counted_from_the_answer_to_the_one_before()
    {
        var clock = new FakeTimeProvider(Start);
        var ledger = Ledger(clock);
        var first = await CallUnderWayAsync(ledger, OneASecond);
        clock.Advance(TimeSpan.FromSeconds(3));
        first.Dispose();

        var tooSoon = await AskAsync(ledger, [OneASecond], TimeSpan.Zero);
        clock.Advance(OneSecond);
        var afterTheWindow = await AskAsync(ledger, [OneASecond], TimeSpan.Zero);

        ShouldBeRefusedFor(tooSoon, OneSecond);
        afterTheWindow.Taken.Should().BeTrue("a whole window has passed since the answer");
    }

    [Fact]
    public async Task A_call_waits_while_the_one_before_is_unanswered_and_goes_a_window_after_its_answer()
    {
        var clock = new ClockThatTellsEachWait(Start);
        var ledger = Ledger(clock);
        var first = await CallUnderWayAsync(ledger, OneASecond);

        var second = AskAsync(ledger, [OneASecond], PlentyOfTime);
        (await clock.NextWaitAsync("the second call to wait")).Should().Be(OneSecond);
        clock.Advance(OneSecond);
        await clock.NextWaitAsync("the second call to wait on, because the first is still unanswered");
        clock.Advance(TimeSpan.FromSeconds(0.5));
        first.Dispose();
        (await clock.NextWaitAsync("the second call to count from the answer")).Should().Be(OneSecond);
        clock.Advance(OneSecond);

        await Settle.ForAsync(second, "the second call to go a window after the answer");
        (await second).Taken.Should().BeTrue();
    }

    [Fact]
    public async Task A_call_whose_longest_wait_passes_while_the_one_before_is_unanswered_is_told_the_longest_it_can_take()
    {
        var clock = new ClockThatTellsEachWait(Start);
        var ledger = Ledger(clock);
        await CallUnderWayAsync(ledger, OneASecond);

        var second = AskAsync(ledger, [OneASecond], TimeSpan.FromSeconds(3));
        for (var waited = 0; waited < 3; waited++)
        {
            await clock.NextWaitAsync("the second call to wait on");
            clock.Advance(OneSecond);
        }

        await Settle.ForAsync(second, "the second call to be refused");
        ShouldBeRefusedFor(await second, CallTimeout - TimeSpan.FromSeconds(3) + OneSecond);
    }

    [Fact]
    public async Task A_call_that_even_an_answer_now_would_not_let_go_in_time_is_refused_at_once()
    {
        var ledger = Ledger(new FakeTimeProvider(Start));
        await CallUnderWayAsync(ledger, OneASecond);

        var second = await AskAsync(ledger, [OneASecond], TimeSpan.FromMilliseconds(500));

        ShouldBeRefusedFor(second, CallTimeout + OneSecond);
    }

    [Fact]
    public async Task As_many_calls_as_the_budget_counts_may_be_under_way_at_once()
    {
        var ledger = Ledger(new FakeTimeProvider(Start));
        await CallUnderWayAsync(ledger, TwoAMinute);
        await CallUnderWayAsync(ledger, TwoAMinute);

        var third = await AskAsync(ledger, [TwoAMinute], PlentyOfTime);

        ShouldBeRefusedFor(third, CallTimeout + TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task A_turn_never_given_back_counts_as_ended_when_its_call_must_have_timed_out()
    {
        var clock = new FakeTimeProvider(Start);
        var ledger = Ledger(clock);
        await CallUnderWayAsync(ledger, OneASecond);
        clock.Advance(CallTimeout + OneSecond);

        (await AskAsync(ledger, [OneASecond], TimeSpan.Zero)).Taken.Should().BeTrue();
    }

    [Fact]
    public async Task A_refused_call_is_not_counted_and_is_told_its_wait_in_whole_seconds()
    {
        var clock = new FakeTimeProvider(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, OneASecond);
        clock.Advance(TimeSpan.FromMilliseconds(250));

        var refused = await AskAsync(ledger, [OneASecond], TimeSpan.FromMilliseconds(500));
        clock.Advance(TimeSpan.FromMilliseconds(750));
        var afterTheWindow = await AskAsync(ledger, [OneASecond], TimeSpan.Zero);

        ShouldBeRefusedFor(refused, OneSecond);
        afterTheWindow.Taken.Should().BeTrue("the refused call is not counted");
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

        ShouldBeRefusedFor(third, TimeSpan.FromHours(23));
    }

    [Fact]
    public async Task A_call_with_room_in_its_budget_still_goes_after_one_that_asked_before_it()
    {
        var threeADay = Budget(3, TimeSpan.FromDays(1));
        var clock = new ClockThatTellsEachWait(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, OneASecond, threeADay);
        var waiting = AskAsync(ledger, [OneASecond, threeADay], PlentyOfTime);
        await clock.NextWaitAsync("the second call to wait for its turn");

        var after = await AskAsync(ledger, [threeADay], TimeSpan.Zero);

        after.Taken.Should().BeFalse("the call before it on the same budget has not gone yet");
        clock.Advance(OneSecond);
        await Settle.ForAsync(waiting, "the second call to go");
    }

    [Fact]
    public async Task A_call_moves_up_when_one_that_asked_before_it_is_cancelled()
    {
        var clock = new ClockThatTellsEachWait(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, OneASecond);
        using var cancel = new CancellationTokenSource();
        var ahead = AskAsync(ledger, [OneASecond], PlentyOfTime, cancel.Token);
        await clock.NextWaitAsync("the call ahead to wait");
        var behind = AskAsync(ledger, [OneASecond], PlentyOfTime);
        (await clock.NextWaitAsync("the call behind to wait")).Should().Be(2 * OneSecond);

        await cancel.CancelAsync();

        (await clock.NextWaitAsync("the call behind to move up")).Should().Be(OneSecond);
        clock.Advance(OneSecond);
        await Settle.ForAsync(behind, "the call behind to go");
        (await behind).Taken.Should().BeTrue();
        var cancelled = async () => await ahead;
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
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
        var clock = new ClockThatTellsEachWait(Start);
        var ledger = Ledger(clock);
        await CallAnsweredAtOnceAsync(ledger, TwoADay);
        await CallAnsweredAtOnceAsync(ledger, OneASecond);
        using var cancel = new CancellationTokenSource();

        var waiting = AskAsync(ledger, [OneASecond, TwoADay], PlentyOfTime, cancel.Token);
        await clock.NextWaitAsync("the call to wait for its turn");
        await cancel.CancelAsync();
        var cancelled = async () => await waiting;
        await cancelled.Should().ThrowAsync<OperationCanceledException>();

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
        clock.Advance(TimeSpan.FromHours(1));
        var afterTheFirstLeaves = await AskAsync(Ledger(clock), [TwoADay], TimeSpan.Zero);

        beforeTheFirstLeaves.Taken.Should().BeFalse("a new ledger on the same folder reads the day's two calls");
        afterTheFirstLeaves.Taken.Should().BeTrue("the first call has left the day");
        JsonSerializer.Deserialize<long[]>(File.ReadAllBytes(Path.Combine(_folder, TwoADay.Id + ".json")))
            .Should().HaveCount(2, "a kept window holds only the calls inside it");
    }

    [Fact]
    public async Task A_restart_counts_a_call_under_way_to_its_timeout_and_an_answered_one_from_its_answer()
    {
        var clock = new FakeTimeProvider(Start);
        var first = await CallUnderWayAsync(Ledger(clock), OneADay);

        var whileUnderWay = await AskAsync(Ledger(clock), [OneADay], PlentyOfTime);
        first.Dispose();
        var onceAnswered = await AskAsync(Ledger(clock), [OneADay], PlentyOfTime);

        ShouldBeRefusedFor(whileUnderWay, TimeSpan.FromDays(1) + CallTimeout);
        ShouldBeRefusedFor(onceAnswered, TimeSpan.FromDays(1));
    }

    [Fact]
    public async Task A_short_window_is_kept_in_memory_only()
    {
        await CallAnsweredAtOnceAsync(Ledger(new FakeTimeProvider(Start)), OneASecond);

        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
    }
}
