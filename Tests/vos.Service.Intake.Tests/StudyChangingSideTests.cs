using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;

namespace vos.Service.Intake.Tests;

public class StudyChangingSideTests
{
    private static readonly DateTime First = new(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Second = First.AddMinutes(5);
    private static readonly DateTime Third = Second.AddMinutes(5);

    private static readonly StudyChange Raise = new(Site, Population, JsonSerializer.SerializeToElement(800), null);
    private static readonly StudyChange WithdrawLevels = new(Study, Levels, null, null, Withdraw: true);

    private static StudyChangeModel LastChangedInReview() => new StudyChangeModel().Relate(StudyChangeModel.Submission, "lastChangedBy", ReviewingSide);

    private static StudyChangeVerdict Judge(StudyChangeModel model, ChangingSide side, params StudyChange[] changes)
    {
        var snapshot = model.Build();
        return StudyChangeJudge.Judge(
            changes, StudyChangeReader.ReadInputs(snapshot), StudyChangeReader.ReadStudy(snapshot, WillowBend.SubmissionId)!, side);
    }

    [Fact]
    public void The_reviewing_sides_first_change_relates_the_submission_to_it_in_the_same_write()
    {
        var fragment = Judge(new(), ChangingSide.Reviewing, Raise).Fragment!;

        fragment.Things.Should().ContainSingle().Which.Id.Should().Be(Site);
        var made = fragment.Relationships.Should().ContainSingle().Subject;
        (made.Subject, made.Predicate, made.Target).Should().Be((StudyChangeModel.Submission, LastChangedBy, ReviewingSide));
    }

    [Fact]
    public void The_reviewing_sides_next_change_relates_nothing_again() =>
        Judge(LastChangedInReview(), ChangingSide.Reviewing, Raise).Fragment!.Relationships.Should().BeEmpty();

    [Fact]
    public void The_submitters_next_change_withdraws_the_relationship_in_the_same_write()
    {
        var fragment = Judge(LastChangedInReview(), ChangingSide.Submitter, Raise).Fragment!;

        fragment.Things.Should().ContainSingle();
        var withdrawn = fragment.Retractions.Should().ContainSingle().Subject;
        (withdrawn.Subject, withdrawn.Predicate, withdrawn.Target).Should().Be((StudyChangeModel.Submission, LastChangedBy, ReviewingSide));
    }

    [Fact]
    public void A_submitters_change_to_a_study_nobody_reviewed_writes_no_side()
    {
        var fragment = Judge(new(), ChangingSide.Submitter, Raise).Fragment!;

        fragment.Relationships.Should().BeEmpty();
        fragment.Retractions.Should().BeEmpty();
    }

    [Fact]
    public void A_request_that_only_withdraws_a_value_states_its_side_in_a_write_of_its_own()
    {
        var verdict = Judge(new StudyChangeModel().Stating(Study, "townhomeLevels", 3), ChangingSide.Reviewing, WithdrawLevels);

        verdict.Withdrawals.Should().ContainSingle();
        verdict.Fragment!.Things.Should().BeEmpty();
        verdict.Fragment.Relationships.Should().ContainSingle().Which.Predicate.Should().Be(LastChangedBy);
    }

    [Fact]
    public void A_request_that_changes_nothing_states_no_side() =>
        Judge(new StudyChangeModel().Stating(Site, "population", 800), ChangingSide.Reviewing, Raise).Fragment.Should().BeNull();

    [Fact]
    public void A_refused_request_states_no_side() =>
        Judge(new(), ChangingSide.Reviewing, Raise with { Value = JsonSerializer.SerializeToElement(0) }).Fragment.Should().BeNull();

    private static ModelChange PopulationChanged(DateTime at, object? before, object? after) =>
        new(at, Site, "Site", "population", Element(before), Element(after), null);

    private static ModelChange SideTaken(DateTime at, bool withdrawn = false) =>
        new(at, StudyChangeModel.Submission, "Submission", null, null, null, new RelationshipChanged(LastChangedBy, ReviewingSide, "ReviewingSide", withdrawn));

    private static JsonElement? Element(object? value) => value is null ? null : JsonSerializer.SerializeToElement(value);

    private static IEnumerable<string?> SidesOf(StudyChangeModel model, bool more, params ModelChange[] changes)
    {
        var snapshot = model.Build();
        return StudyChangeHistoryReader.Read(
                StudyChangeReader.ReadInputs(snapshot), StudyChangeReader.ReadStudy(snapshot, WillowBend.SubmissionId)!, new ModelChanges(more, changes))
            .Steps.Select(step => step.ChangedBy?["en"]);
    }

    [Fact]
    public void Each_step_carries_the_words_of_the_side_that_was_last_at_its_instant() =>
        SidesOf(new(), more: false,
                PopulationChanged(First, 500, 600), SideTaken(Second), PopulationChanged(Second, 600, 700),
                SideTaken(Third, withdrawn: true), PopulationChanged(Third, 700, 800))
            .Should().Equal(null, "the reviewing side", null);

    [Fact]
    public void A_value_withdrawn_after_the_write_is_the_same_sides_change() =>
        SidesOf(LastChangedInReview(), more: false,
                SideTaken(First), PopulationChanged(First, 500, 600), PopulationChanged(Second, 600, null))
            .Should().Equal("the reviewing side", "the reviewing side");

    [Fact]
    public void A_list_cut_before_its_first_switch_takes_the_side_that_switch_ended() =>
        SidesOf(new(), more: true,
                PopulationChanged(First, 400, 500), PopulationChanged(Second, 500, 600), SideTaken(Third, withdrawn: true), PopulationChanged(Third, 600, 700))
            .Should().Equal("the reviewing side", null);

    [Fact]
    public void A_list_with_no_switch_in_it_takes_the_side_the_submission_holds_now() =>
        SidesOf(LastChangedInReview(), more: true, PopulationChanged(First, 400, 500), PopulationChanged(Second, 500, 600))
            .Should().Equal("the reviewing side");

    [Fact]
    public void The_model_is_asked_for_the_submissions_side_as_well()
    {
        var snapshot = new StudyChangeModel().Build();

        var (things, _, predicates) = StudyChangeHistoryReader.MarkedIn(
            StudyChangeReader.ReadInputs(snapshot), StudyChangeReader.ReadStudy(snapshot, WillowBend.SubmissionId)!);

        things.Should().Contain(StudyChangeModel.Submission);
        predicates.Should().Contain(LastChangedBy);
    }
}
