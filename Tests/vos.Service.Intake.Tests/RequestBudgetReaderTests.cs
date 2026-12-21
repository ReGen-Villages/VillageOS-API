using System.Text.RegularExpressions;
using FluentAssertions;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Intake.Tests;

public class RequestBudgetReaderTests
{
    private const string PerVerifiedTicket = "RequestBudgetPerVerifiedTicket";
    private const string WithoutATicket = "RequestBudgetWithoutATicket";
    private const string PerVerifiedAddress = "SubmissionsPerVerifiedAddress";

    private static DeclaredModel Budgets(
        long verifiedCount = 200, long verifiedSeconds = 600, long unverifiedCount = 20, long unverifiedSeconds = 600,
        long submissionCount = 40, long submissionSeconds = 3600) =>
        WithSubmissionBudget(new DeclaredModel()
            .Stating(PerVerifiedTicket,
                (RequestBudgetReader.RequestCountProperty, verifiedCount), (RequestBudgetReader.WindowSecondsProperty, verifiedSeconds))
            .Bound(LandIntakeRoles.VerifiedRequestBudget, PerVerifiedTicket)
            .Stating(WithoutATicket,
                (RequestBudgetReader.RequestCountProperty, unverifiedCount), (RequestBudgetReader.WindowSecondsProperty, unverifiedSeconds))
            .Bound(LandIntakeRoles.UnverifiedRequestBudget, WithoutATicket), submissionCount, submissionSeconds);

    private static DeclaredModel WithSubmissionBudget(DeclaredModel model, long count = 40, long seconds = 3600) => model
        .Stating(PerVerifiedAddress, (RequestBudgetReader.RequestCountProperty, count), (RequestBudgetReader.WindowSecondsProperty, seconds))
        .Bound(LandIntakeRoles.SubmissionBudget, PerVerifiedAddress);

    [Fact]
    public void Every_budget_is_read_from_the_thing_its_role_binds()
    {
        var read = RequestBudgetReader.Read(Budgets(
            verifiedCount: 150, verifiedSeconds: 300, unverifiedCount: 15, unverifiedSeconds: 900,
            submissionCount: 30, submissionSeconds: 7200).Build());

        read.Verified.Should().Be(new RequestBudget(150, TimeSpan.FromSeconds(300)));
        read.Unverified.Should().Be(new RequestBudget(15, TimeSpan.FromSeconds(900)));
        read.Submissions.Should().Be(new RequestBudget(30, TimeSpan.FromSeconds(7200)));
        read.FallbackReasons.Should().BeEmpty();
    }

    [Fact]
    public void A_model_binding_no_budget_falls_back_for_each_and_says_why()
    {
        var read = RequestBudgetReader.Read(new DeclaredModel().Build());

        read.Verified.Should().Be(RequestBudget.Fallback);
        read.Unverified.Should().Be(RequestBudget.Fallback);
        read.Submissions.Should().Be(RequestBudget.Fallback);
        read.FallbackReasons.Should().HaveCount(3)
            .And.Contain(reason => Regex.IsMatch(reason, $@"\b{LandIntakeRoles.VerifiedRequestBudget.Word}\b"))
            .And.Contain(reason => Regex.IsMatch(reason, $@"\b{LandIntakeRoles.UnverifiedRequestBudget.Word}\b"))
            .And.Contain(reason => Regex.IsMatch(reason, $@"\b{LandIntakeRoles.SubmissionBudget.Word}\b"));
    }

    [Fact]
    public void A_submission_budget_with_a_window_under_a_minute_falls_back()
    {
        var read = RequestBudgetReader.Read(Budgets(submissionSeconds: 30).Build());

        read.Submissions.Should().Be(RequestBudget.Fallback);
        read.FallbackReasons.Should().ContainSingle().Which.Should().Contain(PerVerifiedAddress);
    }

    [Fact]
    public void A_budget_stating_no_request_count_falls_back()
    {
        var model = WithSubmissionBudget(new DeclaredModel()
            .Stating(PerVerifiedTicket, (RequestBudgetReader.WindowSecondsProperty, 600L))
            .Bound(LandIntakeRoles.VerifiedRequestBudget, PerVerifiedTicket)
            .Stating(WithoutATicket, (RequestBudgetReader.RequestCountProperty, 20L), (RequestBudgetReader.WindowSecondsProperty, 600L))
            .Bound(LandIntakeRoles.UnverifiedRequestBudget, WithoutATicket));

        var read = RequestBudgetReader.Read(model.Build());

        read.Verified.Should().Be(RequestBudget.Fallback);
        read.FallbackReasons.Should().ContainSingle().Which.Should().Contain(PerVerifiedTicket);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-5L)]
    [InlineData(3_000_000_000L)]
    public void A_request_count_no_limiter_can_hold_falls_back(long count)
    {
        var read = RequestBudgetReader.Read(Budgets(unverifiedCount: count, verifiedCount: 3_000_000_000L).Build());

        read.Unverified.Should().Be(RequestBudget.Fallback);
        read.FallbackReasons.Should().Contain(reason => reason.Contains(WithoutATicket));
    }

    [Fact]
    public void A_verified_budget_below_the_budget_without_a_ticket_falls_back()
    {
        var read = RequestBudgetReader.Read(Budgets(verifiedCount: 10, unverifiedCount: 20).Build());

        read.Verified.Should().Be(RequestBudget.Fallback);
        read.Unverified.Should().Be(new RequestBudget(20, TimeSpan.FromSeconds(600)));
        read.FallbackReasons.Should().ContainSingle().Which.Should().Contain("10").And.Contain("20");
    }

    [Theory]
    [InlineData(59L, 600L)]
    [InlineData(600L, 0L)]
    public void A_window_under_a_minute_falls_back(long verifiedSeconds, long unverifiedSeconds)
    {
        var read = RequestBudgetReader.Read(Budgets(verifiedSeconds: verifiedSeconds, unverifiedSeconds: unverifiedSeconds).Build());

        (verifiedSeconds < 60 ? read.Verified : read.Unverified).Should().Be(RequestBudget.Fallback);
        (verifiedSeconds < 60 ? read.Unverified : read.Verified).Window.Should().Be(TimeSpan.FromSeconds(600));
        read.FallbackReasons.Should().ContainSingle();
    }

    [Fact]
    public void A_role_binding_two_budgets_falls_back_rather_than_choosing_one()
    {
        var model = Budgets()
            .Stating("Another budget", (RequestBudgetReader.RequestCountProperty, 500L), (RequestBudgetReader.WindowSecondsProperty, 600L))
            .Bound(LandIntakeRoles.VerifiedRequestBudget, "Another budget");

        var read = RequestBudgetReader.Read(model.Build());

        read.Verified.Should().Be(RequestBudget.Fallback);
        read.FallbackReasons.Should().ContainSingle().Which.Should().Contain(LandIntakeRoles.VerifiedRequestBudget.Word);
    }

    [Fact]
    public void The_read_asks_for_every_budget_role_and_what_they_bind()
    {
        var selector = RequestBudgetReader.Selector();

        selector.Ids.Should().BeEquivalentTo(RoleBindings.Identifiers(
            LandIntakeRoles.VerifiedRequestBudget, LandIntakeRoles.UnverifiedRequestBudget, LandIntakeRoles.SubmissionBudget));
        selector.Traverse.Should().ContainSingle().Which.Should().Be(RoleBindings.FollowBindings);
        selector.IncludeRelationships.Should().BeTrue();
    }
}
