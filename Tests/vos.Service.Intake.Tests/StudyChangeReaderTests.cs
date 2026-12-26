using FluentAssertions;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;
using StudyChange = vos.Service.Intake.Models.StudyChange;

namespace vos.Service.Intake.Tests;

// What the two reads behind a change ask the platform for.
public class StudyChangeReaderTests
{
    private static SubscriptionSelector StudySelector(params StudyChange[] changes) => StudyChangeReader.StudySelector(
        WillowBend.SubmissionId, changes, StudyChangeReader.ReadInputs(new StudyChangeModel().Build()));

    // A kind's members are every submitter's Things, so neither read may reach them.
    [Fact]
    public void Neither_read_asks_for_the_members_of_a_kind()
    {
        foreach (var selector in (SubscriptionSelector[])[StudyChangeReader.InputsSelector(), StudySelector(new StudyChange(Site, Population, null, null))])
        {
            selector.All.Should().BeFalse();
            (selector.Types, selector.TypeIds, selector.BoundTypes).Should().Be((null, null, null));
            selector.Traverse.Should().NotContain(rule => rule.Predicate == PlatformPredicates.Is);
            selector.Relationships.Should().NotContain(rule => rule.Predicate == PlatformPredicates.Is && rule.Direction != "outgoing");
        }
    }

    [Fact]
    public void A_site_is_followed_back_to_the_submission_that_proposes_it()
    {
        var selector = StudyChangeReader.SubmissionOfSelector(Site);

        selector.Ids.Should().Equal(Site);
        var step = selector.Traverse.Should().ContainSingle().Subject;
        (step.PredicateRole, step.Direction).Should().Be((LandIntakeRoles.ProposedSite.Id, "incoming"));
        StudyChangeReader.SubmissionIdOf(new StudyChangeModel().Build(), Site).Should().Be(WillowBend.SubmissionId);
        StudyChangeReader.SubmissionIdOf(new StudyChangeModel().Build(), Study).Should().BeNull();
    }

    [Fact]
    public void The_read_of_a_study_names_what_is_changed_and_what_is_chosen()
    {
        var selector = StudySelector(new StudyChange(Greenhouse, Included, null, null), new StudyChange(Study, HasStreetLayout, null, Radial));

        selector.Ids.Should().Contain([Site, Study, Submission, Greenhouse, Radial]);
        selector.Relationships.Should().Contain(rule => rule.Predicate == HasStreetLayout.ToString() && rule.Direction == "outgoing");
    }

    // An identifier sent by a stranger's browser is asked for only as a Thing, never followed as a predicate.
    [Fact]
    public void An_input_the_model_does_not_mark_is_not_followed()
    {
        var unmarked = Guid.NewGuid();

        StudySelector(new StudyChange(Study, unmarked, null, Radial)).Relationships.Should()
            .NotContain(rule => rule.Predicate == unmarked.ToString());
    }
}
