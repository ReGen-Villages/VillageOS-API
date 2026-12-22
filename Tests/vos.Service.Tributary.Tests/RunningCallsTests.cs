using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using vos.Service.Tributary.Services;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Tributary.Tests;

public class RunningCallsTests
{
    private static readonly TimeSpan OneVisit = TimeSpan.FromSeconds(20);

    private readonly FakeTimeProvider _clock = new();
    private readonly RunningCalls<string> _calls;
    private int _started;

    public RunningCallsTests() => _calls = new RunningCalls<string>(_clock);

    private Task<string?> VisitAsync(Task<RunningCalls<string>.Ended> call, string key = "2025", CancellationToken cancellationToken = default) =>
        _calls.VisitAsync(key, () => { Interlocked.Increment(ref _started); return call; }, OneVisit, cancellationToken);

    private static Task<RunningCalls<string>.Ended> Answered(string answer) =>
        Task.FromResult(new RunningCalls<string>.Ended(answer, IsOnDisk: false));

    private async Task<TaskCompletionSource<RunningCalls<string>.Ended>> LeftRunningAsync()
    {
        var call = new TaskCompletionSource<RunningCalls<string>.Ended>();
        var visit = VisitAsync(call.Task);
        await Settle.UntilAsync(() => _started == 1, "the call starts");
        _clock.Advance(OneVisit);
        await Settle.ForAsync(visit, "the visit ends");
        (await visit).Should().BeNull();
        return call;
    }

    // On a pool thread what waits for the call runs before the setting returns; under the test runner's own context it would be queued.
    private static Task EndAsync(Action end) => Task.Run(end);

    [Fact]
    public async Task An_outcome_nobody_comes_back_for_within_ten_minutes_is_forgotten()
    {
        var call = await LeftRunningAsync();
        await EndAsync(() => call.SetException(new HttpRequestException("The source closed the connection.")));

        _clock.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));

        (await VisitAsync(Answered("asked again"))).Should().Be("asked again");
        _started.Should().Be(2);
    }

    [Fact]
    public async Task An_outcome_is_held_for_ten_minutes()
    {
        var call = await LeftRunningAsync();
        await EndAsync(() => call.SetResult(new RunningCalls<string>.Ended("held", IsOnDisk: false)));

        _clock.Advance(TimeSpan.FromMinutes(10));

        (await VisitAsync(Answered("asked again"))).Should().Be("held");
        _started.Should().Be(1);
    }

    [Fact]
    public async Task An_answer_on_the_disk_is_not_held_as_well()
    {
        var call = await LeftRunningAsync();
        await EndAsync(() => call.SetResult(new RunningCalls<string>.Ended("on the disk", IsOnDisk: true)));

        (await VisitAsync(Answered("read from the disk"))).Should().Be("read from the disk");
        _started.Should().Be(2);
    }

    [Fact]
    public async Task A_visit_that_is_called_off_leaves_the_call_running()
    {
        using var calledOff = new CancellationTokenSource();
        var call = new TaskCompletionSource<RunningCalls<string>.Ended>();
        var visit = VisitAsync(call.Task, cancellationToken: calledOff.Token);
        await calledOff.CancelAsync();
        await Settle.ForAsync(visit, "the visit ends when it is called off");
        (await visit).Should().BeNull();

        var second = VisitAsync(Answered("asked again"));
        call.SetResult(new RunningCalls<string>.Ended("the first call's answer", IsOnDisk: false));

        (await second).Should().Be("the first call's answer");
    }

    [Fact]
    public async Task Calls_with_different_keys_run_beside_each_other()
    {
        await LeftRunningAsync();

        (await VisitAsync(Answered("another year"), key: "2024")).Should().Be("another year");
    }
}
