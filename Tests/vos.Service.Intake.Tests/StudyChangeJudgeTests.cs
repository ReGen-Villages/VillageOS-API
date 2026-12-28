using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;
using RefusalCode = vos.Service.Intake.Models.RefusalCode;
using StatedValue = vos.Service.Intake.Models.StatedValue;
using StudyChange = vos.Service.Intake.Models.StudyChange;
using TypedValue = vos.Service.Intake.Models.TypedValue;

namespace vos.Service.Intake.Tests;

// What a submitter may change in their own study, judged against what the model marks, bounds and counts.
public class StudyChangeJudgeTests
{
    private static StudyChange Set(Guid thing, Guid input, object? value) =>
        new(thing, input, value is null ? null : JsonSerializer.SerializeToElement(value), null);

    private static StudyChange Choose(Guid thing, Guid input, Guid chosen) => new(thing, input, null, chosen);

    private static StudyChange Withdraw(Guid thing, Guid input) => new(thing, input, null, null, Withdraw: true);

    [Fact]
    public void A_stated_value_is_withdrawn_and_the_same_request_again_finds_nothing_to_withdraw()
    {
        var verdict = Judge(new StudyChangeModel().Stating(Study, "townhomeLevels", 3), Withdraw(Study, Levels));

        verdict.Refused.Should().BeEmpty();
        verdict.Withdrawals.Should().Equal(new StatedValue(Study, "townhomeLevels"));
        Judge(new(), Withdraw(Study, Levels)).Withdrawals.Should().BeEmpty();
        Judge(new(), Withdraw(Study, Levels)).Refused.Should().BeEmpty();
    }

    [Fact]
    public void A_withdrawal_that_brings_back_more_than_there_is_room_for_is_refused()
    {
        var model = new StudyChangeModel().Stating(Study, "townhomeLevels", 1).Stating(Study, "townhomeMostLevels", 1);

        RefusedFor(Judge(model, Withdraw(Study, Levels)), RefusalCode.ChangeOutOfRange);
    }

    [Fact]
    public void A_share_is_withdrawn_for_the_figure_it_falls_back_to()
    {
        var verdict = Judge(new StudyChangeModel().Stating(UrbanLand, "statedSharePercent", 20.0), Withdraw(UrbanLand, Share));

        verdict.Refused.Should().BeEmpty();
        verdict.Withdrawals.Should().Equal(new StatedValue(UrbanLand, "statedSharePercent"));
    }

    [Fact]
    public void A_share_that_would_fall_back_to_more_than_there_is_room_for_is_not_withdrawn()
    {
        var model = new StudyChangeModel().Stating(UrbanLand, "statedSharePercent", 20.0).Stating(UrbanLand, "mostSharePercent", 25.0);

        RefusedFor(Judge(model, Withdraw(UrbanLand, Share)), RefusalCode.ChangeOutOfRange);
    }

    [Fact]
    public void A_share_with_nothing_to_take_its_place_is_not_withdrawn()
    {
        var model = new StudyChangeModel()
            .Stating(UrbanLand, "statedSharePercent", 20.0).Stating(UrbanLand, "shareByDefaultPercent", null);

        RefusedFor(Judge(model, Withdraw(UrbanLand, Share)), RefusalCode.ChangeNotAdjustable);
    }

    [Fact]
    public void A_first_share_below_the_figure_it_replaces_is_taken_whatever_room_there_is() =>
        Judge(new StudyChangeModel().Stating(UrbanLand, "mostSharePercent", 10.0), Set(UrbanLand, Share, 25)).Refused.Should().BeEmpty();

    // The figure it falls back to can move later, and the person's own does not.
    [Fact]
    public void A_first_share_equal_to_the_figure_it_replaces_is_written() =>
        Judge(new(), Set(UrbanLand, Share, 30)).Fragment!.Things.Should().ContainSingle();

    [Fact]
    public void A_share_the_person_stated_is_what_a_raise_is_measured_from()
    {
        var model = new StudyChangeModel().Stating(UrbanLand, "statedSharePercent", 50.0);

        Judge(model, Set(UrbanLand, Share, 45)).Refused.Should().BeEmpty();
        RefusedFor(Judge(model, Set(UrbanLand, Share, 51)), RefusalCode.ChangeOutOfRange);
    }

    [Fact]
    public void An_input_the_model_does_not_mark_is_not_withdrawn() =>
        RefusedFor(Judge(new(), Withdraw(Site, SiteNotes)), RefusalCode.ChangeNotAdjustable);

    [Fact]
    public void A_change_that_gives_a_value_and_withdraws_it_is_unreadable() =>
        RefusedFor(Judge(new(), Set(Study, Levels, 3) with { Withdraw = true }), RefusalCode.ChangeUnreadable);

    [Fact]
    public void A_choice_is_replaced_and_never_withdrawn() =>
        RefusedFor(Judge(new(), Withdraw(Study, HasStreetLayout)), RefusalCode.ChangeUnreadable);

    [Fact]
    public void A_refused_change_keeps_every_stated_value()
    {
        var model = new StudyChangeModel().Stating(Study, "townhomeLevels", 3);

        Judge(model, Withdraw(Study, Levels), Set(Site, Population, 0)).Withdrawals.Should().BeEmpty();
    }

    [Fact]
    public void A_withdrawal_alone_returns_a_decided_submission_to_review()
    {
        var model = new StudyChangeModel().Stating(Study, "townhomeLevels", 3).Relate(Submission, "resolvedAs", Rejected);

        var verdict = Judge(model, Withdraw(Study, Levels));

        verdict.ReturnedToReview.Should().BeTrue();
        verdict.Withdrawals.Should().ContainSingle();
    }

    private static StudyChangeVerdict Judge(StudyChangeModel model, params StudyChange[] changes)
    {
        var snapshot = model.Build();
        var inputs = StudyChangeReader.ReadInputs(snapshot);
        return StudyChangeJudge.Judge(
            changes, inputs, StudyChangeReader.ReadStudy(snapshot, WillowBend.SubmissionId)!, ChangingSide.Submitter);
    }

    private static void RefusedFor(StudyChangeVerdict verdict, string code, int index = 0)
    {
        verdict.Fragment.Should().BeNull("nothing is written when a change is refused");
        verdict.Refused.Should().ContainSingle();
        verdict.Refused[0].Code.Should().Be(code);
        verdict.Refused[0].Index.Should().Be(index);
    }

    [Fact]
    public void A_marked_value_within_its_bounds_is_written_in_the_type_its_kind_declares()
    {
        var verdict = Judge(new(), Set(Site, Population, 800));

        verdict.Refused.Should().BeEmpty();
        var written = verdict.Fragment!.Things.Should().ContainSingle().Subject;
        written.Id.Should().Be(Site);
        written.Name.Should().Be("Willow Bend Site");
        written.Properties["population"].Should().Be(TypedValue.Written("vos.LongInteger", 800L));
    }

    [Fact]
    public void Several_changes_are_one_fragment_with_each_thing_in_it_once()
    {
        var fragment = Judge(new(),
            Set(Site, Population, 800), Set(Site, HouseholdSize, 2.4), Set(Greenhouse, Included, true),
            Choose(Study, HasStreetLayout, Radial)).Fragment!;

        fragment.Things.Select(thing => thing.Id).Should().BeEquivalentTo([Site, Greenhouse]);
        fragment.Things.Single(thing => thing.Id == Site).Properties.Keys.Should().BeEquivalentTo(["population", "householdSize"]);
        fragment.Things.Single(thing => thing.Id == Greenhouse).Properties["includedByPerson"]
            .Should().Be(TypedValue.Written("vos.Boolean", true), "the mark on a kind holds for each kind beneath it");
        fragment.Relationships.Should().ContainSingle();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100_001)]
    public void A_value_outside_the_bounds_is_refused_with_the_bounds(int population)
    {
        var verdict = Judge(new(), Set(Site, Population, population));

        RefusedFor(verdict, RefusalCode.ChangeOutOfRange);
        verdict.Refused[0].Values.Should().Contain("least", 1.0).And.Contain("most", 100_000.0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100_000)]
    public void A_value_on_a_bound_is_taken(int population) =>
        Judge(new(), Set(Site, Population, population)).Refused.Should().BeEmpty();

    [Theory]
    [InlineData(2.35, false)]
    [InlineData(2.3, true)]
    [InlineData(11.9, true)]
    public void A_value_is_on_its_step_counted_from_the_lowest(double size, bool taken)
    {
        var verdict = Judge(new(), Set(Site, HouseholdSize, size));

        if (taken) verdict.Refused.Should().BeEmpty();
        else RefusedFor(verdict, RefusalCode.ChangeOffStep);
    }

    public static TheoryData<Guid, Guid, object?> Unreadable => new()
    {
        { Site, Population, "many" },
        { Site, Population, true },
        { Site, HouseholdSize, null },
        { Greenhouse, Included, 1 },
    };

    [Theory]
    [MemberData(nameof(Unreadable))]
    public void A_value_of_another_type_or_none_is_refused(Guid thing, Guid input, object? value) =>
        RefusedFor(Judge(new(), Set(thing, input, value)), RefusalCode.ChangeUnreadable);

    [Fact]
    public void A_choice_given_for_an_input_that_takes_a_value_is_refused() =>
        RefusedFor(Judge(new(), Choose(Site, Population, Grid)), RefusalCode.ChangeUnreadable);

    [Fact]
    public void A_change_naming_a_value_and_a_choice_is_refused() =>
        RefusedFor(Judge(new(), new StudyChange(Site, Population, JsonSerializer.SerializeToElement(800), Grid)),
            RefusalCode.ChangeUnreadable);

    [Fact]
    public void A_property_the_model_does_not_mark_is_refused() =>
        RefusedFor(Judge(new(), Set(Site, SiteNotes, "north slope")), RefusalCode.ChangeNotAdjustable);

    [Fact]
    public void An_input_of_another_kind_than_the_thing_is_refused() =>
        RefusedFor(Judge(new(), Set(Site, Share, 10)), RefusalCode.ChangeNotAdjustable);

    [Fact]
    public void A_thing_of_another_submitter_and_one_that_does_not_exist_read_the_same()
    {
        var others = Judge(new(), Set(OtherUrbanLand, Share, 10));
        var nobodys = Judge(new(), Set(Guid.NewGuid(), Share, 10));

        RefusedFor(others, RefusalCode.ChangeNotYours);
        nobodys.Refused.Should().BeEquivalentTo(others.Refused);
    }

    [Fact]
    public void Each_refused_change_is_named_by_its_place_and_the_good_ones_are_not_written()
    {
        var verdict = Judge(new(), Set(Site, Population, 800), Set(Site, HouseholdSize, 40), Set(OtherUrbanLand, Share, 10));

        verdict.Fragment.Should().BeNull();
        verdict.Refused.Select(refused => (refused.Index, refused.Code)).Should()
            .Equal((1, RefusalCode.ChangeOutOfRange), (2, RefusalCode.ChangeNotYours));
    }

    [Fact]
    public void One_input_of_one_thing_changed_twice_is_refused() =>
        RefusedFor(Judge(new(), Set(Site, Population, 800), Set(Site, Population, 900)), RefusalCode.ChangeUnreadable, index: 1);

    [Theory]
    [InlineData(40, true)]
    [InlineData(41, false)]
    public void A_share_is_raised_no_further_than_the_figure_the_model_holds(double share, bool taken)
    {
        var verdict = Judge(new(), Set(UrbanLand, Share, share));

        if (taken) verdict.Refused.Should().BeEmpty();
        else
        {
            RefusedFor(verdict, RefusalCode.ChangeOutOfRange);
            verdict.Refused[0].Values.Should().Contain("most", 40.0);
        }
    }

    [Fact]
    public void A_highest_the_study_only_inherits_still_holds()
    {
        var verdict = Judge(new(), Set(Study, Levels, 4));

        RefusedFor(verdict, RefusalCode.ChangeOutOfRange);
        verdict.Refused[0].Values.Should().Contain("most", 3.0);
        Judge(new(), Set(Study, Levels, 3)).Fragment!.Things.Should().ContainSingle();
    }

    [Fact]
    public void A_highest_the_study_states_wins_over_the_one_it_inherits() =>
        Judge(new StudyChangeModel().Stating(Study, "townhomeMostLevels", 5), Set(Study, Levels, 4)).Refused.Should().BeEmpty();

    [Fact]
    public void An_inherited_value_asked_for_again_is_already_so()
    {
        Judge(new(), Set(Study, Levels, 2)).Fragment.Should().BeNull();
        Judge(new(), Set(Study, Irrigated, true)).Fragment.Should().BeNull();
        Judge(new(), Set(Study, Irrigated, false)).Fragment!.Things.Should().ContainSingle();
    }

    [Fact]
    public void While_the_figure_is_unknown_the_fixed_highest_is_the_only_limit()
    {
        StudyChangeModel Unknown() => new StudyChangeModel().Stating(UrbanLand, "mostSharePercent", null);

        Judge(Unknown(), Set(UrbanLand, Share, 100)).Refused.Should().BeEmpty();
        RefusedFor(Judge(Unknown(), Set(UrbanLand, Share, 101)), RefusalCode.ChangeOutOfRange);
    }

    // Each is within the room its own Thing has, and the two together are not.
    [Fact]
    public void Two_raises_judged_by_the_same_figure_are_not_taken_in_one_request() =>
        RefusedFor(Judge(new(), Set(UrbanLand, Share, 40), Set(FoodLand, Share, 70)), RefusalCode.ChangesRaisedTogether, index: 1);

    [Fact]
    public void A_raise_and_a_lowering_are_taken_in_one_request() =>
        Judge(new(), Set(UrbanLand, Share, 40), Set(FoodLand, Share, 50)).Refused.Should().BeEmpty();

    [Fact]
    public void A_new_choice_replaces_the_one_held_in_the_same_fragment()
    {
        var fragment = Judge(new(), Choose(Study, HasStreetLayout, Radial)).Fragment!;

        var chosen = fragment.Relationships.Should().ContainSingle().Subject;
        (chosen.Subject, chosen.Predicate, chosen.Target).Should().Be((Study, HasStreetLayout, Radial));
        var withdrawn = fragment.Retractions.Should().ContainSingle().Subject;
        (withdrawn.Subject, withdrawn.Predicate, withdrawn.Target).Should().Be((Study, HasStreetLayout, Grid));
    }

    [Fact]
    public void A_choice_outside_the_kind_its_rule_reaches_is_refused()
    {
        RefusedFor(Judge(new(), Choose(Study, HasStreetLayout, Rejected)), RefusalCode.ChangeNotOffered);
        RefusedFor(Judge(new(), Choose(Study, HasStreetLayout, Named("StreetLayout"))), RefusalCode.ChangeNotOffered);
    }

    [Fact]
    public void A_choice_on_a_kind_no_rule_counts_it_for_is_refused() =>
        RefusedFor(Judge(new(), Choose(Site, HasStreetLayout, Radial)), RefusalCode.ChangeNotAdjustable);

    [Fact]
    public void What_is_already_so_is_neither_written_nor_refused()
    {
        var verdict = Judge(new(), Set(Site, Population, 500), Choose(Study, HasStreetLayout, Grid));

        verdict.Refused.Should().BeEmpty();
        verdict.Fragment.Should().BeNull();
        verdict.ReturnedToReview.Should().BeFalse();
    }

    [Fact]
    public void A_decided_submission_returns_to_review_though_what_is_asked_is_already_so()
    {
        var verdict = Judge(new StudyChangeModel().Relate(Submission, "resolvedAs", Promoted), Set(Site, Population, 500));

        verdict.ReturnedToReview.Should().BeTrue("the write that withdraws a decision may have failed after the change was written");
        verdict.Fragment!.Things.Should().BeEmpty();
        verdict.Fragment.Retractions.Should().ContainSingle(retracted => retracted.Predicate == ResolvedAs && retracted.Target == Promoted);
    }

    [Fact]
    public void A_refused_change_leaves_the_decision()
    {
        var verdict = Judge(new StudyChangeModel().Relate(Submission, "resolvedAs", Promoted), Set(Site, Population, -1));

        verdict.Refused.Should().ContainSingle();
        verdict.Fragment.Should().BeNull();
        verdict.ReturnedToReview.Should().BeFalse();
    }

    [Fact]
    public void A_waiting_submission_keeps_its_relationships()
    {
        var verdict = Judge(new(), Set(Site, Population, 800));

        verdict.ReturnedToReview.Should().BeFalse();
        verdict.Fragment!.Relationships.Should().BeEmpty();
        verdict.Fragment.Retractions.Should().BeEmpty();
    }

    [Fact]
    public void A_decided_submission_returns_to_review_in_the_same_fragment()
    {
        var verdict = Judge(
            new StudyChangeModel().Relate(Submission, "resolvedAs", Promoted).Relate(Submission, "formerlyResolvedAs", Rejected),
            Set(Site, Population, 800));

        verdict.ReturnedToReview.Should().BeTrue();
        var former = verdict.Fragment!.Relationships.Should().ContainSingle().Subject;
        (former.Subject, former.Predicate, former.Target).Should().Be((Submission, FormerlyResolvedAs, Promoted));
        verdict.Fragment.Retractions.Select(retracted => (retracted.Subject, retracted.Predicate, retracted.Target)).Should()
            .BeEquivalentTo([(Submission, ResolvedAs, Promoted), (Submission, FormerlyResolvedAs, Rejected)]);
    }

    [Fact]
    public void Deciding_the_same_again_keeps_the_former_decision()
    {
        var fragment = Judge(
            new StudyChangeModel().Relate(Submission, "resolvedAs", Promoted).Relate(Submission, "formerlyResolvedAs", Promoted),
            Set(Site, Population, 800)).Fragment!;

        fragment.Relationships.Should().ContainSingle(related => related.Predicate == FormerlyResolvedAs && related.Target == Promoted);
        fragment.Retractions.Should().ContainSingle(retracted => retracted.Predicate == ResolvedAs);
    }

    public static TheoryData<Role> RolesTheRouteNeeds => new()
    {
        LandIntakeRoles.AdjustableBy, LandIntakeRoles.Submitter, LandIntakeRoles.HighestHeldBy, LandIntakeRoles.FallsBackTo, LandIntakeRoles.Requires,
        LandIntakeRoles.Along, LandIntakeRoles.Reaching, LandIntakeRoles.ResolvedAs, LandIntakeRoles.FormerlyResolvedAs,
    };

    [Theory]
    [MemberData(nameof(RolesTheRouteNeeds))]
    public void A_model_binding_one_of_the_roles_to_nothing_was_never_seeded_for_this(Role role)
    {
        var reading = () => StudyChangeReader.ReadInputs(new StudyChangeModel().Unbound(role).Build());

        reading.Should().Throw<ModelNotSeededError>().WithMessage($"*{role.Word}*");
    }
}
