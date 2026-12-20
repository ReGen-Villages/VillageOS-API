using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace vos.Service.Intake.Tests;

public class SubmissionsPerAddressTests
{
    private const string Ana = "mark-of-ana";
    private const string Bruno = "mark-of-bruno";

    private static readonly FakeTimeProvider Clock = new(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));

    private static (SubmissionsPerAddress Submissions, RequestBudgets Budgets, FakeTimeProvider Clock) Allowing(int count, TimeSpan window)
    {
        var budgets = new RequestBudgets();
        budgets.Replace(DeclaredRequestBudgets.Fallback with { Submissions = new RequestBudget(count, window) });
        var clock = new FakeTimeProvider(Clock.GetUtcNow());
        return (new SubmissionsPerAddress(budgets, clock), budgets, clock);
    }

    [Fact]
    public void An_address_may_make_the_budget_s_submissions_and_is_told_how_long_to_wait_for_one_more()
    {
        var (submissions, _, clock) = Allowing(3, TimeSpan.FromHours(1));

        Enumerable.Range(0, 3).Select(_ => submissions.WaitBeforeAnother(Ana)).ToList().Should().AllSatisfy(wait => wait.Should().BeNull());
        clock.Advance(TimeSpan.FromMinutes(20));

        submissions.WaitBeforeAnother(Ana).Should().Be(TimeSpan.FromMinutes(40));
    }

    [Fact]
    public void Another_address_keeps_its_own_count()
    {
        var (submissions, _, _) = Allowing(1, TimeSpan.FromHours(1));

        submissions.WaitBeforeAnother(Ana).Should().BeNull();

        submissions.WaitBeforeAnother(Bruno).Should().BeNull();
        submissions.WaitBeforeAnother(Ana).Should().NotBeNull();
    }

    [Fact]
    public void A_window_that_has_passed_allows_the_full_count_again()
    {
        var (submissions, _, clock) = Allowing(2, TimeSpan.FromHours(1));
        submissions.WaitBeforeAnother(Ana);
        submissions.WaitBeforeAnother(Ana);

        clock.Advance(TimeSpan.FromHours(1));

        submissions.WaitBeforeAnother(Ana).Should().BeNull();
        submissions.WaitBeforeAnother(Ana).Should().BeNull();
        submissions.WaitBeforeAnother(Ana).Should().NotBeNull();
    }

    [Fact]
    public void A_refused_submission_is_not_counted_so_the_wait_does_not_grow()
    {
        var (submissions, _, clock) = Allowing(1, TimeSpan.FromHours(1));
        submissions.WaitBeforeAnother(Ana);

        clock.Advance(TimeSpan.FromMinutes(30));
        submissions.WaitBeforeAnother(Ana).Should().Be(TimeSpan.FromMinutes(30));

        clock.Advance(TimeSpan.FromMinutes(30));
        submissions.WaitBeforeAnother(Ana).Should().BeNull();
    }

    [Fact]
    public void A_budget_raised_in_the_model_applies_to_the_next_submission()
    {
        var (submissions, budgets, _) = Allowing(1, TimeSpan.FromHours(1));
        submissions.WaitBeforeAnother(Ana);

        budgets.Replace(budgets.Current with { Submissions = new RequestBudget(2, TimeSpan.FromHours(1)) });

        submissions.WaitBeforeAnother(Ana).Should().BeNull();
        submissions.WaitBeforeAnother(Ana).Should().NotBeNull();
    }
}
