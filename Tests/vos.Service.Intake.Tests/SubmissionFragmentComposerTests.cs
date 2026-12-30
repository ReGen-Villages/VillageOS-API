using System.Reflection;
using FluentAssertions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.StableIdentifiers;
using Xunit;

namespace vos.Service.Intake.Tests;

// What a submission has to put into the model. The tests about the study, the site and the parcel are the
// executable form of clauses the platform's own fixture pins, so a site built here and a site built by an
// imported building model stay the same shape and one reader serves both.
public class SubmissionFragmentComposerTests
{
    private static ComposedSubmission Compose(Submission submission) =>
        Compose(submission, WillowBend.KnownVocabulary);

    private static ComposedSubmission Compose(Submission submission, DeclaredVocabulary vocabulary) =>
        SubmissionFragmentComposer.Compose(
            submission, WillowBend.KnownPredicates, WillowBend.KnownArchetypes, vocabulary, WillowBend.ArrivedAt,
            elevation: null);

    private static ComposedSubmission Compose(Submission submission, DateTime? arrivedAt) =>
        SubmissionFragmentComposer.Compose(
            submission, WillowBend.KnownPredicates, WillowBend.KnownArchetypes, WillowBend.KnownVocabulary,
            arrivedAt, elevation: null);

    private static ComposedSubmission Compose(Submission submission, AnsweredElevation? elevation) =>
        SubmissionFragmentComposer.Compose(
            submission, WillowBend.KnownPredicates, WillowBend.KnownArchetypes, WillowBend.KnownVocabulary,
            WillowBend.ArrivedAt, elevation);

    private static FragmentThing Record(ComposedSubmission composed) => Named(composed, "Willow Bend Submission");

    private static bool Relates(ComposedSubmission composed, Guid subject, Guid predicate, Guid target) =>
        composed.Fragment.Relationships.Any(edge =>
            edge.Subject == subject && edge.Predicate == predicate && edge.Target == target);

    private static bool IsEdgeTo(ComposedSubmission composed, Guid subject, Guid archetype) =>
        Relates(composed, subject, WillowBend.IsPredicateId, archetype);

    private static FragmentThing Thing(ComposedSubmission composed, Guid id) =>
        composed.Fragment.Things.Single(thing => thing.Id == id);

    private static FragmentThing Named(ComposedSubmission composed, string name) =>
        composed.Fragment.Things.Single(thing => thing.Name == name);

    private static bool Holds(ComposedSubmission composed, Guid subject, Guid target) =>
        Relates(composed, subject, WillowBend.HasPredicateId, target);

    // The project holds the site, not the reverse: a submission is one planner's undertaking and the site is
    // what it is about. A reader walking a project's parts finds the site among them.
    [Fact]
    public void The_project_holds_the_site_the_submission_is_about()
    {
        var composed = Compose(WillowBend.Submission());

        var project = Named(composed, "Willow Bend Regeneration");
        Holds(composed, project.Id, composed.SiteId).Should().BeTrue();
        IsEdgeTo(composed, project.Id, WillowBend.ProjectArchetypeId).Should().BeTrue();
    }

    // Who to ask hangs off what is being asked about, so a contact can change without rewriting the project.
    [Fact]
    public void The_contact_hangs_off_the_project_rather_than_the_site()
    {
        var composed = Compose(WillowBend.Submission());

        var project = Named(composed, "Willow Bend Regeneration");
        var contact = Named(composed, "Contact");
        Holds(composed, project.Id, contact.Id).Should().BeTrue();
        Holds(composed, composed.SiteId, contact.Id).Should().BeFalse(
            "a contact is reached through the project it can be asked about");
        IsEdgeTo(composed, contact.Id, WillowBend.ContactArchetypeId).Should().BeTrue();
    }

    [Fact]
    public void A_project_writes_the_properties_its_archetype_declares()
    {
        var composed = Compose(WillowBend.Submission());

        var project = Named(composed, "Willow Bend Regeneration");
        project.Properties.Should().ContainKeys("country", "nearestCity", "existingDataNotes");
        Named(composed, "Contact").Properties.Should()
            .ContainKeys("fullName", "relationshipToProject", "emailAddress", "phoneNumber");
    }

    // A Thing keeps the history of its own name, so a person's name there would outlast the clearing of the submission.
    [Fact]
    public void The_persons_name_is_written_as_a_property_and_names_no_Thing()
    {
        var contact = WillowBend.Submission().Contact! with { Name = "  Ana Ferreira  " };

        var composed = Compose(WillowBend.Submission() with { Contact = contact });

        Named(composed, "Contact").Properties["fullName"].Value.Should().Be("Ana Ferreira");
        composed.Fragment.Things.Should().NotContain(thing => thing.Name.Contains("Ferreira"));
    }

    // A submission is reviewed and the decision has to reach whoever made it, so who to tell is not among
    // the fields a part-filled wizard may leave out.
    [Fact]
    public void A_submission_naming_nobody_to_tell_the_decision_to_is_refused()
    {
        Assert.Throws<SubmissionError>(() => Compose(WillowBend.Submission() with { Contact = null }))
            .Message.Should().Contain("contact");
    }

    // Land allocation reads the parcel's measured area, and both balances above it read the footprints
    // that allocation writes. A submission with no parcel is therefore accepted, given a reference, and
    // never assessed on anything — which reads to the submitter as the platform having nothing to say
    // about their land. Drawing one is not what is required: the form generates a square from the area
    // already stated, and the boundary source records that it was generated rather than surveyed.
    [Fact]
    public void A_submission_describing_no_land_is_refused()
    {
        Assert.Throws<SubmissionError>(() => Compose(WillowBend.Submission() with { Parcel = null }))
            .Message.Should().Contain("parcel");
    }

    [Fact]
    public void A_contact_nobody_can_be_written_to_is_refused()
    {
        var withoutAnAddress = WillowBend.Submission().Contact! with { EmailAddress = null };

        Assert.Throws<SubmissionError>(() =>
                Compose(WillowBend.Submission() with { Contact = withoutAnAddress }))
            .Message.Should().Contain("contact.emailAddress");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void A_contact_carrying_no_name_is_taken_and_no_name_is_written(string? name)
    {
        var unnamed = WillowBend.Submission().Contact! with { Name = name };

        var composed = Compose(WillowBend.Submission() with { Contact = unnamed });

        Named(composed, "Contact").Properties.Should().ContainKey("emailAddress").And.NotContainKey("fullName");
    }

    // A contact hangs off the project it can be asked about, so a submission carrying no project has
    // nowhere to put the contact every submission has to carry.
    [Fact]
    public void A_submission_naming_no_project_is_refused()
    {
        Assert.Throws<SubmissionError>(() =>
                Compose(WillowBend.Submission() with { Project = null, Contact = null }))
            .Message.Should().Contain("project");
    }

    // The address is what a decision is sent to, so it is stored as it would be written to rather than as
    // it happened to be pasted in.
    [Fact]
    public void An_address_pasted_with_space_around_it_is_stored_without()
    {
        var pasted = WillowBend.Submission().Contact! with { EmailAddress = "  ana.ferreira@example.pt  " };

        var composed = Compose(WillowBend.Submission() with { Contact = pasted });

        Named(composed, "Contact").Properties["emailAddress"].Value
            .Should().Be("ana.ferreira@example.pt");
    }

    private static IEnumerable<FragmentThing> Allocations(ComposedSubmission composed) =>
        composed.Fragment.Things.Where(thing =>
            IsEdgeTo(composed, thing.Id, WillowBend.ProgrammeAllocationArchetypeId));

    // Which category a share is for is asked of the relationship, because that is the only place it is recorded.
    private static FragmentThing AllocationFor(ComposedSubmission composed, string categoryName) =>
        Allocations(composed).Single(thing => Relates(
            composed, thing.Id, WillowBend.CategorizedAsPredicateId, WillowBend.TermId(categoryName)));

    [Fact]
    public void Each_allocation_is_a_thing_of_its_own_the_site_holds()
    {
        var composed = Compose(WillowBend.Submission());

        // The count is what pins the archetype relationship: an allocation is found by it and by nothing else,
        // so one share short of the submitted set means one share reached no archetype.
        var allocations = Allocations(composed).ToList();
        allocations.Should().HaveCount(WillowBend.Submission().Allocations!.Count);
        allocations.Should().OnlyContain(thing =>
            composed.Fragment.Relationships.Any(edge =>
                edge.Subject == composed.SiteId
                && edge.Predicate == WillowBend.HasPredicateId
                && edge.Target == thing.Id));
    }

    // What land allocation reads to work out which footprint a share belongs to. Without this relationship every
    // allocation reads as uncategorised and the analysis computes nothing, which is what a word beside it
    // could never fix: a word cannot be walked to and carries no flags.
    [Fact]
    public void Each_allocation_reaches_the_category_the_model_declares()
    {
        var composed = Compose(WillowBend.Submission());

        foreach (var name in WillowBend.AllocationCategoryNames)
            Allocations(composed)
                .Should().ContainSingle(thing =>
                    Relates(composed, thing.Id, WillowBend.CategorizedAsPredicateId, WillowBend.TermId(name)),
                    $"'{name}' has to be reached by exactly one share, through the category Thing the model declares");
    }

    [Fact]
    public void The_parcel_reaches_the_way_its_boundary_was_obtained()
    {
        var composed = Compose(WillowBend.Submission());

        Relates(composed, composed.ParcelId!.Value, WillowBend.ObtainedByPredicateId,
            WillowBend.TermId("drawn-by-hand")).Should().BeTrue();
    }

    [Fact]
    public void A_border_imported_from_a_file_reaches_that_way_of_obtaining_it()
    {
        var submission = WillowBend.Submission();

        var composed = Compose(submission with
        {
            Parcel = submission.Parcel! with { BoundarySource = WillowBend.Word("imported-from-file") },
        });

        Relates(composed, composed.ParcelId!.Value, WillowBend.ObtainedByPredicateId,
            WillowBend.TermId("imported-from-file")).Should().BeTrue();
    }

    // A term reached by a relationship and copied into a property beside it says the same thing twice, and the
    // copy is the half no reader can walk from and no range can judge. Two readings of one value can also
    // come to disagree, which nothing would notice.
    [Theory]
    [InlineData("allocationCategory")]
    [InlineData("boundarySource")]
    public void A_term_the_fragment_reaches_by_an_edge_is_not_also_written_as_a_word(string word)
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Things.Should().NotContain(thing => thing.Properties.ContainsKey(word));
    }

    // The predicate is the model's own, and the readers on the other side follow it by the mark it carries.
    // A predicate minted here would carry no mark, so the relationship would be written and never followed — the
    // silent half of this failure rather than the loud one.
    [Fact]
    public void The_predicates_a_vocabulary_is_reached_through_are_never_minted_into_the_fragment()
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Things.Select(thing => thing.Id).Should()
            .NotContain(WillowBend.CategorizedAsPredicateId).And
            .NotContain(WillowBend.ObtainedByPredicateId);
    }

    [Fact]
    public void An_allocation_writes_the_properties_its_archetype_declares()
    {
        var composed = Compose(WillowBend.Submission());

        AllocationFor(composed, "residential").Properties["sharePercent"].Value.Should().Be(22.0);
    }

    // The shared analysis declares an allocation's area as a formula over its own share and the parcel its
    // site holds, and a derived property refuses every value write — so writing a submitted area would not
    // duplicate the answer, it would fail the whole fragment. An allocation carries its share and nothing
    // else this service could write.
    [Fact]
    public void An_allocation_carries_no_figure_the_model_works_out_for_itself()
    {
        var composed = Compose(WillowBend.Submission() with
        {
            Allocations = [new SubmittedAllocation { Category = WillowBend.Word("residential"), SharePercent =22 }],
        });

        AllocationFor(composed, "residential").Properties.Keys.Should().Equal("sharePercent");
    }

    // Shares are normalised across the chosen categories further down the analysis, so a set that does not
    // reach a hundred is a wizard part-filled. Refusing it here would reject a submission mid-save.
    [Fact]
    public void Shares_that_do_not_add_to_a_hundred_are_taken_as_given()
    {
        var composed = Compose(WillowBend.Submission() with
        {
            Allocations = [new SubmittedAllocation { Category = WillowBend.Word("residential"), SharePercent =12 }],
        });

        Allocations(composed).Single().Properties["sharePercent"].Value.Should().Be(12.0);
    }

    // The vocabulary is the model's, so a project whose programme divides differently declares its own terms
    // and this service is not rebuilt. The category is unknown to every list anyone could have compiled in
    // here, and the model declaring it is the whole of what makes it resolve.
    [Fact]
    public void A_category_this_service_has_never_heard_of_resolves_when_the_model_declares_it()
    {
        var silvopasture = new DeclaredTerm("silvopasture", WillowBend.TermId("silvopasture"));
        var vocabulary = WillowBend.KnownVocabulary with
        {
            AllocationCategories = new DeclaredTerms(
                WillowBend.KnownVocabulary.AllocationCategories.Predicate, [silvopasture]),
        };

        var composed = Compose(
            WillowBend.Submission() with
            {
                Allocations = [new SubmittedAllocation { Category = WillowBend.Word("silvopasture"), SharePercent =100 }],
            },
            vocabulary);

        var allocation = Allocations(composed).Single();
        Relates(composed, allocation.Id, WillowBend.CategorizedAsPredicateId, silvopasture.Id).Should().BeTrue();
        allocation.Name.Should().Be("Willow Bend silvopasture");
    }

    // A word no term matches is refused by naming what the model declares, so a planner is corrected by the
    // vocabulary the analysis will read rather than by a list this service was compiled with.
    [Fact]
    public void A_category_the_model_does_not_declare_is_refused_naming_each_declared_term()
    {
        var refusal = Assert.Throws<SubmissionError>(() => Compose(WillowBend.Submission() with
        {
            Allocations = [new SubmittedAllocation { Category = WillowBend.Word("silvopasture"), SharePercent =100 }],
        }));

        refusal.Message.Should().Contain("allocation.category").And.Contain(WillowBend.Word("silvopasture"));
        foreach (var declared in WillowBend.AllocationCategoryNames)
            refusal.Message.Should().Contain(WillowBend.Word(declared)).And.Contain(declared);
    }

    [Theory]
    [InlineData("allocation.category")]
    [InlineData("hazard.hazardType")]
    [InlineData("hazard.reportedLevel")]
    [InlineData("parcel.boundarySource")]
    public void A_word_sent_by_its_name_is_refused(string field)
    {
        var submission = WillowBend.Submission();
        var byName = field switch
        {
            "allocation.category" => submission with
            {
                Allocations = [new SubmittedAllocation { Category = "residential", SharePercent = 100 }],
            },
            "hazard.hazardType" => submission with { Hazards = [new SubmittedHazard { HazardType = "river-flood" }] },
            "hazard.reportedLevel" => submission with
            {
                Hazards = [new SubmittedHazard { HazardType = WillowBend.Word("river-flood"), ReportedLevel = "high" }],
            },
            _ => submission with { Parcel = submission.Parcel! with { BoundarySource = "drawn-by-hand" } },
        };

        var refusal = Assert.Throws<SubmissionError>(() => Compose(byName));

        refusal.AsRefusal().Code.Should().Be(RefusalCode.TermUnknown);
        refusal.Message.Should().Contain(field);
    }

    [Fact]
    public void Two_allocations_naming_one_category_are_refused_naming_the_category()
    {
        var refusal = Assert.Throws<SubmissionError>(() => Compose(WillowBend.Submission() with
        {
            Allocations =
            [
                new SubmittedAllocation { Category = WillowBend.Word("residential"), SharePercent =22 },
                new SubmittedAllocation { Category = WillowBend.Word("residential"), SharePercent =30 },
            ],
        }));

        refusal.AsRefusal().Code.Should().Be(RefusalCode.SharesDisagree);
        refusal.Message.Should().Contain("'residential'");
    }

    // Identity comes from the category, not from a position in the list, so a wizard that reorders them
    // re-posts onto the same Things rather than building a second set beside the first.
    [Fact]
    public void Reordering_the_allocations_lands_on_the_same_things()
    {
        var submission = WillowBend.Submission();
        var reversed = submission with { Allocations = [.. submission.Allocations!.Reverse()] };

        // Which identifier each category landed on, not merely the set of identifiers minted: a producer
        // deriving them from a position in the list mints the same set either way and hands them to
        // different categories, which a comparison of sets alone reads as unchanged.
        static Dictionary<string, Guid> ByCategory(ComposedSubmission composed) =>
            WillowBend.AllocationCategoryNames.ToDictionary(
                name => name, name => AllocationFor(composed, name).Id);

        ByCategory(Compose(reversed)).Should().BeEquivalentTo(ByCategory(Compose(submission)));
    }

    [Fact]
    public void A_submission_with_no_allocations_mints_none()
    {
        var composed = Compose(WillowBend.Submission() with { Allocations = null });

        Allocations(composed).Should().BeEmpty();
        composed.Fragment.Relationships.Should()
            .NotContain(edge => edge.Target == WillowBend.ProgrammeAllocationArchetypeId);
    }

    private static IEnumerable<FragmentThing> Hazards(ComposedSubmission composed) =>
        composed.Fragment.Things.Where(thing =>
            IsEdgeTo(composed, thing.Id, WillowBend.HazardAssessmentArchetypeId));

    private static FragmentThing HazardOf(ComposedSubmission composed, Guid hazardType) =>
        Hazards(composed).Single(thing => Relates(composed, thing.Id, WillowBend.AssessesPredicateId, hazardType));

    // The discovery run grades one hazard per assessment the site has, so a site with none is graded on
    // nothing — which is what every submitted site was, because no form asks about hazards and a
    // submission naming none minted none. A landowner is asking which hazards apply to their land, not
    // asking the platform to grade a list they supplied.
    [Fact]
    public void Every_hazard_the_model_knows_of_is_assessed_even_where_the_submission_names_none()
    {
        var composed = Compose(WillowBend.Submission() with { Hazards = null });

        Hazards(composed).Should().HaveCount(WillowBend.HazardTypeNames.Length);
        foreach (var hazardType in WillowBend.HazardTypeNames)
            HazardOf(composed, WillowBend.TermId(hazardType)).Should().NotBeNull();
    }

    // A hazard the submitter raised and one nobody mentioned are the same assessment of the same land, so
    // naming one must not produce a second Thing beside the one every site gets.
    [Fact]
    public void A_hazard_the_submission_names_is_the_same_assessment_the_site_would_have_anyway()
    {
        var composed = Compose(WillowBend.Submission());

        Hazards(composed).Should().HaveCount(WillowBend.HazardTypeNames.Length);
    }

    // A level the submitter has seen, kept where the portal's grading cannot reach it: `reportedLevel`
    // takes facts and `hazardLevel` takes observations. Written into the graded one it would join the
    // portal's series, read as a grading, and be gone at the next discovery run.
    [Fact]
    public void A_level_the_submitter_reports_is_written_and_related_apart_from_the_graded_one()
    {
        var composed = Compose(WillowBend.Submission() with
        {
            Hazards = [new SubmittedHazard { HazardType = WillowBend.Word("river-flood"), ReportedLevel = WillowBend.Word("high") }],
        });

        var flood = HazardOf(composed, WillowBend.TermId("river-flood"));
        flood.Properties["reportedLevel"].Value.Should().Be("high");
        flood.Properties.Should().NotContainKey("hazardLevel",
            "what the portal grades is an observation this producer may not write");
        Relates(composed, flood.Id, WillowBend.ReportedAsPredicateId, WillowBend.TermId("high"))
            .Should().BeTrue();
    }

    // Saying nothing about a hazard is the ordinary case, and has to read as saying nothing — a level
    // filled in on their behalf would be a report nobody made.
    [Fact]
    public void A_hazard_reported_without_a_level_carries_none()
    {
        var composed = Compose(WillowBend.Submission() with
        {
            Hazards = [new SubmittedHazard { HazardType = WillowBend.Word("river-flood") }],
        });

        HazardOf(composed, WillowBend.TermId("river-flood")).Properties.Should().NotContainKey("reportedLevel");
        composed.Fragment.Relationships.Should()
            .NotContain(edge => edge.Predicate == WillowBend.ReportedAsPredicateId);
    }

    // The words are the model's, so a level it does not declare is refused rather than written through as
    // free text — the same rule every other submitted word obeys.
    [Fact]
    public void A_level_the_model_does_not_declare_is_refused()
    {
        var refusal = Assert.Throws<SubmissionError>(() => Compose(WillowBend.Submission() with
        {
            Hazards = [new SubmittedHazard { HazardType = WillowBend.Word("river-flood"), ReportedLevel = WillowBend.Word("catastrophic") }],
        }));

        refusal.Message.Should().Contain("hazard.reportedLevel");
    }

    // What the assessment is about, as a relationship to the Thing the model declares. A word could name a hazard
    // that exists nowhere and nothing would notice; nothing can be asked of it either — not what it means,
    // not which other sites carry it.
    [Fact]
    public void A_hazard_reaches_the_type_the_model_declares_and_carries_no_word_for_it()
    {
        var composed = Compose(WillowBend.Submission());

        var flood = HazardOf(composed, WillowBend.TermId("river-flood"));

        flood.Properties.Should().NotContainKey("hazardType",
            "a word beside the edge can be read but not walked from, and the two can come to disagree");
        Relates(composed, flood.Id, WillowBend.AssessesPredicateId, WillowBend.TermId("river-flood"))
            .Should().BeTrue();
    }

    // The predicate comes from the model, like the term. One minted here would carry no mark, so every
    // reader that follows this vocabulary by mark would miss the relationship entirely.
    [Fact]
    public void The_edge_to_a_hazard_type_uses_the_predicate_the_model_declares()
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Things.Should().NotContain(thing => thing.Id == WillowBend.AssessesPredicateId,
            "a predicate the model already holds is used as it stands, never minted beside it");
    }

    [Fact]
    public void A_hazard_the_model_declares_no_type_for_is_refused_naming_what_it_does_declare()
    {
        var refusal = Assert.Throws<SubmissionError>(() => Compose(WillowBend.Submission() with
        {
            Hazards = [new SubmittedHazard { HazardType = WillowBend.Word("volcano") }],
        }));

        refusal.Message.Should().Contain("hazard.hazardType").And.Contain(WillowBend.Word("volcano"));
        foreach (var declared in WillowBend.HazardTypeNames)
            refusal.Message.Should().Contain(declared);
    }

    private static IEnumerable<FragmentThing> Horizons(ComposedSubmission composed) =>
        composed.Fragment.Things.Where(thing => IsEdgeTo(composed, thing.Id, WillowBend.SoilHorizonArchetypeId));

    private static ComposedSubmission ComposeWithSoil(Submission submission)
    {
        var vocabulary = WillowBend.KnownVocabulary with
        {
            SoilDepths = new DeclaredTerms(
                new DeclaredTerm("assesses", WillowBend.AssessesPredicateId),
                [.. WillowBend.SoilDepthNames.Select(depth => new DeclaredTerm(depth, WillowBend.TermId(depth)))]),
        };
        var archetypes = WillowBend.KnownArchetypes with
        {
            SoilHorizon = new DeclaredTerm("SoilHorizon", WillowBend.SoilHorizonArchetypeId),
        };
        return SubmissionFragmentComposer.Compose(
            submission, WillowBend.KnownPredicates, archetypes, vocabulary, WillowBend.ArrivedAt, elevation: null);
    }

    [Fact]
    public void Every_soil_depth_the_model_declares_is_a_horizon_the_site_has()
    {
        var composed = ComposeWithSoil(WillowBend.Submission());
        var site = Named(composed, "Willow Bend");

        Horizons(composed).Should().HaveCount(WillowBend.SoilDepthNames.Length);
        foreach (var depth in WillowBend.SoilDepthNames)
        {
            var horizon = Horizons(composed).Single(thing =>
                Relates(composed, thing.Id, WillowBend.AssessesPredicateId, WillowBend.TermId(depth)));
            horizon.Name.Should().Be($"Willow Bend {depth}");
            Holds(composed, site.Id, horizon.Id).Should().BeTrue();
        }
    }

    [Fact]
    public void A_horizon_never_shares_an_identifier_with_a_hazard_assessment()
    {
        var composed = ComposeWithSoil(WillowBend.Submission());

        Horizons(composed).Select(thing => thing.Id).Should().NotIntersectWith(Hazards(composed).Select(thing => thing.Id));
    }

    [Fact]
    public void Every_land_cover_class_the_model_declares_is_a_share_the_site_has()
    {
        var vocabulary = WillowBend.KnownVocabulary with
        {
            LandCoverClasses = new DeclaredTerms(
                new DeclaredTerm("assesses", WillowBend.AssessesPredicateId),
                [.. WillowBend.LandCoverClassNames.Select(name => new DeclaredTerm(name, WillowBend.TermId(name)))]),
        };
        var archetypes = WillowBend.KnownArchetypes with
        {
            LandCoverShare = new DeclaredTerm("LandCoverShare", WillowBend.LandCoverShareArchetypeId),
        };

        var composed = SubmissionFragmentComposer.Compose(
            WillowBend.Submission(), WillowBend.KnownPredicates, archetypes, vocabulary, WillowBend.ArrivedAt, elevation: null);
        var site = Named(composed, "Willow Bend");
        var shares = composed.Fragment.Things.Where(thing => IsEdgeTo(composed, thing.Id, WillowBend.LandCoverShareArchetypeId)).ToList();

        shares.Should().HaveCount(WillowBend.LandCoverClassNames.Length);
        foreach (var name in WillowBend.LandCoverClassNames)
        {
            var share = shares.Single(thing => Relates(composed, thing.Id, WillowBend.AssessesPredicateId, WillowBend.TermId(name)));
            share.Name.Should().Be($"Willow Bend {name}");
            Holds(composed, site.Id, share.Id).Should().BeTrue();
        }
    }

    private static DeclaredTerms Assessed(string[] names) => new(
        new DeclaredTerm("assesses", WillowBend.AssessesPredicateId),
        [.. names.Select(name => new DeclaredTerm(name, WillowBend.TermId(name)))]);

    private static DeclaredVocabulary TerrainVocabulary => WillowBend.KnownVocabulary with
    {
        SlopeClasses = Assessed(WillowBend.SlopeClassNames),
        AspectDirections = Assessed(WillowBend.AspectNames),
    };

    private static ResolvedArchetypes TerrainArchetypes => WillowBend.KnownArchetypes with
    {
        SlopeClassShare = new DeclaredTerm("SlopeClassShare", WillowBend.SlopeClassShareArchetypeId),
        AspectShare = new DeclaredTerm("AspectShare", WillowBend.AspectShareArchetypeId),
    };

    private static ComposedSubmission ComposeWith(ResolvedArchetypes archetypes, DeclaredVocabulary vocabulary) =>
        SubmissionFragmentComposer.Compose(
            WillowBend.Submission(), WillowBend.KnownPredicates, archetypes, vocabulary, WillowBend.ArrivedAt, elevation: null);

    private static ComposedSubmission ComposeWithTerrain() => ComposeWith(TerrainArchetypes, TerrainVocabulary);

    private static List<FragmentThing> SharesOf(ComposedSubmission composed, Guid archetype) =>
        [.. composed.Fragment.Things.Where(thing => IsEdgeTo(composed, thing.Id, archetype))];

    private static void AssertTheSiteHasASharePerTerm(ComposedSubmission composed, Guid archetype, string[] names)
    {
        var site = Named(composed, "Willow Bend");
        var shares = SharesOf(composed, archetype);

        shares.Should().HaveCount(names.Length);
        foreach (var name in names)
        {
            var share = shares.Single(thing => Relates(composed, thing.Id, WillowBend.AssessesPredicateId, WillowBend.TermId(name)));
            share.Name.Should().Be($"Willow Bend {name}");
            Holds(composed, site.Id, share.Id).Should().BeTrue();
        }
    }

    [Fact]
    public void Every_slope_class_the_model_declares_is_a_share_the_site_has() =>
        AssertTheSiteHasASharePerTerm(ComposeWithTerrain(), WillowBend.SlopeClassShareArchetypeId, WillowBend.SlopeClassNames);

    [Fact]
    public void Every_aspect_the_model_declares_is_a_share_the_site_has() =>
        AssertTheSiteHasASharePerTerm(ComposeWithTerrain(), WillowBend.AspectShareArchetypeId, WillowBend.AspectNames);

    [Fact]
    public void A_slope_share_and_an_aspect_share_of_one_name_are_two_Things()
    {
        var composed = ComposeWithTerrain();
        var slope = SharesOf(composed, WillowBend.SlopeClassShareArchetypeId).Single(thing => thing.Name == "Willow Bend Flat");
        var aspect = SharesOf(composed, WillowBend.AspectShareArchetypeId).Single(thing => thing.Name == "Willow Bend Flat");

        slope.Id.Should().NotBe(aspect.Id);
    }

    [Fact]
    public void A_model_declaring_no_slope_class_or_aspect_composes_no_share_of_either()
    {
        var composed = ComposeWith(TerrainArchetypes, WillowBend.KnownVocabulary);

        SharesOf(composed, WillowBend.SlopeClassShareArchetypeId).Should().BeEmpty();
        SharesOf(composed, WillowBend.AspectShareArchetypeId).Should().BeEmpty();
    }

    [Fact]
    public void A_model_binding_no_share_archetype_composes_no_share_for_the_classes_it_declares() =>
        ComposeWith(WillowBend.KnownArchetypes, TerrainVocabulary).Fragment.Things
            .Should().NotContain(thing => thing.Name == "Willow Bend Flat");

    [Fact]
    public void A_model_declaring_no_soil_vocabulary_composes_no_horizon()
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Things.Should().NotContain(thing => thing.Name.EndsWith("From0To5Centimetres"));
    }

    // A term added to the model reaches the next submission without this service being rebuilt, which is
    // the whole reason the types are Things.
    [Fact]
    public void A_type_the_model_adds_is_accepted_without_a_change_here()
    {
        var declared = WillowBend.KnownVocabulary;
        var withVolcano = declared with
        {
            HazardTypes = new DeclaredTerms(
                declared.HazardTypes.Predicate,
                [.. declared.HazardTypes.Terms, new DeclaredTerm("volcano", WillowBend.TermId("volcano"))]),
        };

        var composed = SubmissionFragmentComposer.Compose(
            WillowBend.Submission() with { Hazards = [new SubmittedHazard { HazardType = WillowBend.Word("volcano") }] },
            WillowBend.KnownPredicates, WillowBend.KnownArchetypes, withVolcano, WillowBend.ArrivedAt,
            elevation: null);

        Relates(composed, HazardOf(composed, WillowBend.TermId("volcano")).Id, WillowBend.AssessesPredicateId,
            WillowBend.TermId("volcano")).Should().BeTrue();
    }

    // The whole point of the archetype change: a hazard says which source assessed it by hanging off that
    // source, so a reader can walk from one to the other. A name copied onto the hazard could be walked to
    // by nothing, and could disagree with the source's own with nothing to notice.
    [Fact]
    public void A_hazard_hangs_off_the_source_that_assessed_it()
    {
        var composed = Compose(WillowBend.Submission());

        var flood = HazardOf(composed, WillowBend.TermId("river-flood"));
        var source = Named(composed, "National flood portal");

        Holds(composed, flood.Id, source.Id).Should().BeTrue();
        IsEdgeTo(composed, source.Id, WillowBend.SubmittedSourceArchetypeId).Should().BeTrue();
        flood.Properties.Should().NotContainKey("assessmentSource",
            "the source is a Thing this hangs off, not a name copied onto it");
    }

    // One portal read twice is one source. Minting it per hazard would leave two Things a reader cannot tell
    // apart, and discovery resolving one would leave the other stale.
    [Fact]
    public void Two_hazards_citing_one_source_share_that_source()
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Things.Where(thing => thing.Name == "National flood portal").Should().HaveCount(1);
        var cited = WillowBend.Submission().Hazards!.Select(hazard => Guid.Parse(hazard.HazardType!));
        foreach (var hazardType in cited)
            Holds(composed, HazardOf(composed, hazardType).Id, Named(composed, "National flood portal").Id)
                .Should().BeTrue();
    }

    // A level a planner remembered is a recollection. It arrives as an observation when the source is
    // resolved, and a submission writing one would make an unassessed hazard read as assessed.
    [Fact]
    public void A_hazard_carries_no_level_and_no_date()
    {
        var composed = Compose(WillowBend.Submission());

        Hazards(composed).Should().OnlyContain(thing =>
            !thing.Properties.ContainsKey("hazardLevel") && !thing.Properties.ContainsKey("assessedOn"));
    }

    [Fact]
    public void Each_hazard_is_a_thing_of_its_own_the_site_holds()
    {
        var composed = Compose(WillowBend.Submission());

        var hazards = Hazards(composed).ToList();
        hazards.Should().HaveCount(WillowBend.HazardTypeNames.Length);
        hazards.Should().OnlyContain(thing => Holds(composed, composed.SiteId, thing.Id));
        hazards.Should().OnlyContain(thing =>
            IsEdgeTo(composed, thing.Id, WillowBend.HazardAssessmentArchetypeId));
    }

    [Fact]
    public void Two_assessments_of_one_hazard_are_refused()
    {
        var refusal = Assert.Throws<SubmissionError>(() => Compose(WillowBend.Submission() with
        {
            Hazards =
            [
                new SubmittedHazard { HazardType = WillowBend.Word("river-flood") },
                new SubmittedHazard { HazardType = WillowBend.Word("river-flood") },
            ],
        }));

        refusal.AsRefusal().Code.Should().Be(RefusalCode.HazardsDisagree);
        refusal.Message.Should().Contain("'river-flood'");
    }

    // One source is one Thing, so a second description has nowhere to land. Keeping the first silently would
    // leave the planner believing the second was recorded, which is the fault the whole submission path
    // refuses everywhere else.
    [Fact]
    public void One_source_described_two_ways_is_refused()
    {
        var refusal = Assert.Throws<SubmissionError>(() => Compose(WillowBend.Submission() with
        {
            Hazards =
            [
                new SubmittedHazard
                {
                    HazardType = WillowBend.Word("river-flood"),
                    Source = new SubmittedDataSource { Name = "Portal", CoverageDescription = "Rivers." },
                },
                new SubmittedHazard
                {
                    HazardType = WillowBend.Word("wildfire"),
                    Source = new SubmittedDataSource { Name = "Portal", CoverageDescription = "Forests." },
                },
            ],
        }));

        refusal.Message.Should().Contain("Rivers.").And.Contain("Forests.");
    }

    // A second mention that adds no description is the same source said again, not a disagreement.
    [Fact]
    public void One_source_mentioned_again_without_a_description_is_accepted()
    {
        var composed = Compose(WillowBend.Submission());

        Named(composed, "National flood portal").Properties["coverageDescription"].Value
            .Should().Be("Mainland river catchments, updated yearly.");
    }

    [Fact]
    public void A_hazard_named_without_a_source_still_mints()
    {
        var composed = Compose(WillowBend.Submission() with
        {
            Hazards = [new SubmittedHazard { HazardType = WillowBend.Word("landslide") }],
        });

        Relates(composed, HazardOf(composed, WillowBend.TermId("landslide")).Id, WillowBend.AssessesPredicateId,
            WillowBend.TermId("landslide")).Should().BeTrue();
        composed.Fragment.Relationships.Should()
            .NotContain(edge => edge.Target == WillowBend.SubmittedSourceArchetypeId);
    }

    [Fact]
    public void The_study_relates_to_its_site_by_studies()
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Relationships.Should().ContainSingle(edge =>
            edge.Subject == composed.StudyId
            && edge.Predicate == WillowBend.StudiesPredicateId
            && edge.Target == composed.SiteId);
    }

    // Readers find a study through the role binding its archetype, so the study `is` whatever the model bound
    // and carries no mark of its own.
    [Fact]
    public void The_study_is_the_archetype_the_site_study_role_binds()
    {
        var composed = Compose(WillowBend.Submission());

        Relates(composed, composed.StudyId, WillowBend.IsPredicateId, WillowBend.KnownVocabulary.SiteStudy.Id)
            .Should().BeTrue();
    }

    // A coverage and a shortfall are properties of one study's demand, so the study holds a demand of its
    // own under each archetype the analysis declares rather than sharing the analysis's. Found by the mark
    // the analysis carries, so a third demand is minted here with nothing in the producer changing.
    [Fact]
    public void The_study_holds_a_demand_of_its_own_under_each_the_analysis_declares()
    {
        var composed = Compose(WillowBend.Submission());

        foreach (var (demand, _) in WillowBend.WaterDemandNames)
        {
            var held = Named(composed, $"Willow Bend Site Study {demand}");
            Holds(composed, composed.StudyId, held.Id).Should().BeTrue();
            IsEdgeTo(composed, held.Id, WillowBend.TermId(demand)).Should().BeTrue();
            held.Properties.Should().BeEmpty("everything a demand holds is declared on its archetype");
        }
    }

    // Which demands came before is written as relationships rather than left to be worked out from serving orders
    // at every recompute, so the reduction that adds up what they took ranges over what these relationships reach.
    [Fact]
    public void Each_demand_relates_to_every_demand_served_before_it()
    {
        var composed = Compose(WillowBend.Submission());

        ServedBefore(composed, "DomesticDemand").Should().BeEmpty();
        ServedBefore(composed, "IrrigationDemand").Should()
            .Equal(Named(composed, "Willow Bend Site Study DomesticDemand").Id);
    }

    private static IEnumerable<Guid> ServedBefore(ComposedSubmission composed, string demand) =>
        composed.Fragment.Relationships
            .Where(edge => edge.Subject == Named(composed, $"Willow Bend Site Study {demand}").Id
                           && edge.Predicate == WillowBend.ServedAfterPredicateId)
            .Select(edge => edge.Target);

    // A model doing no water analysis declares no demands, and the study holds none rather than the
    // producer refusing the submission over an analysis it was not asked for.
    [Fact]
    public void A_model_declaring_no_water_demands_mints_none()
    {
        var composed = Compose(
            WillowBend.Submission(), WillowBend.KnownVocabulary with { WaterDemands = [] });

        composed.Fragment.Relationships.Should()
            .NotContain(edge => edge.Predicate == WillowBend.ServedAfterPredicateId);
        var demandKinds = WillowBend.KnownVocabulary.WaterDemands.Select(demand => demand.Id).ToHashSet();
        composed.Fragment.Relationships.Should()
            .NotContain(edge => edge.Predicate == WillowBend.IsPredicateId && demandKinds.Contains(edge.Target));
    }

    [Fact]
    public void The_study_holds_one_Thing_of_each_kind_every_study_holds_under_the_identifier_an_import_derives()
    {
        var park = new KindEachStudyHolds("Park", WillowBend.TermId("Park"), "element");
        var composed = Compose(WillowBend.Submission(), WillowBend.KnownVocabulary with { KindsEachStudyHolds = [park] });

        var held = Named(composed, "Willow Bend Site Study Park");
        held.Id.Should().Be(StableIdentifier.DeriveVersion5(composed.StudyId, $"element:{park.Id}"));
        held.Properties.Should().BeEmpty("everything the element holds is declared on its kind");
        Holds(composed, composed.StudyId, held.Id).Should().BeTrue();
        IsEdgeTo(composed, held.Id, park.Id).Should().BeTrue();
    }

    public enum DeclaredKind { WaterDemand, AllocationCategory, HazardType, SoilDepth }

    private static readonly Guid FirstKindId = WillowBend.TermId("FirstKind");
    private static readonly Guid SecondKindId = WillowBend.TermId("SecondKind");

    private static ComposedSubmission ComposeDeclaring(DeclaredKind declared, params DeclaredTerm[] kinds)
    {
        var submission = WillowBend.Submission() with { Allocations = [], Hazards = [] };
        var vocabulary = WillowBend.KnownVocabulary;
        var archetypes = WillowBend.KnownArchetypes;
        switch (declared)
        {
            case DeclaredKind.WaterDemand:
                vocabulary = vocabulary with
                {
                    WaterDemands = [.. kinds.Select((kind, order) => new DeclaredDemand(kind.Name, kind.Id, order))],
                };
                break;
            case DeclaredKind.AllocationCategory:
                vocabulary = vocabulary with
                {
                    AllocationCategories = new DeclaredTerms(vocabulary.AllocationCategories.Predicate, kinds),
                };
                submission = submission with
                {
                    Allocations = [.. kinds.Select(kind =>
                        new SubmittedAllocation { Category = kind.Id.ToString(), SharePercent = 50 })],
                };
                break;
            case DeclaredKind.HazardType:
                vocabulary = vocabulary with { HazardTypes = new DeclaredTerms(vocabulary.HazardTypes.Predicate, kinds) };
                break;
            case DeclaredKind.SoilDepth:
                vocabulary = vocabulary with
                {
                    SoilDepths = new DeclaredTerms(new DeclaredTerm("assesses", WillowBend.AssessesPredicateId), kinds),
                };
                archetypes = archetypes with
                {
                    SoilHorizon = new DeclaredTerm("SoilHorizon", WillowBend.SoilHorizonArchetypeId),
                };
                break;
        }
        return SubmissionFragmentComposer.Compose(
            submission, WillowBend.KnownPredicates, archetypes, vocabulary, WillowBend.ArrivedAt, elevation: null);
    }

    private static Guid ComposedFor(ComposedSubmission composed, DeclaredKind declared, Guid kind)
    {
        var reachedBy = declared switch
        {
            DeclaredKind.WaterDemand => WillowBend.IsPredicateId,
            DeclaredKind.AllocationCategory => WillowBend.CategorizedAsPredicateId,
            _ => WillowBend.AssessesPredicateId,
        };
        return composed.Fragment.Relationships
            .Single(edge => edge.Predicate == reachedBy && edge.Target == kind).Subject;
    }

    // Names are not unique on this platform and a model may rename a Thing in place, so a composed Thing's identifier
    // comes from the identifier of the declared Thing it stands for.
    [Theory]
    [InlineData(DeclaredKind.WaterDemand)]
    [InlineData(DeclaredKind.AllocationCategory)]
    [InlineData(DeclaredKind.HazardType)]
    [InlineData(DeclaredKind.SoilDepth)]
    public void Two_declared_kinds_of_one_name_each_compose_a_Thing_of_their_own(DeclaredKind declared)
    {
        var composed = ComposeDeclaring(declared,
            new DeclaredTerm("SharedName", FirstKindId), new DeclaredTerm("SharedName", SecondKindId));

        ComposedFor(composed, declared, FirstKindId).Should().NotBe(ComposedFor(composed, declared, SecondKindId));
    }

    [Theory]
    [InlineData(DeclaredKind.WaterDemand)]
    [InlineData(DeclaredKind.AllocationCategory)]
    [InlineData(DeclaredKind.HazardType)]
    [InlineData(DeclaredKind.SoilDepth)]
    public void A_kind_renamed_in_the_model_composes_onto_the_same_Thing(DeclaredKind declared)
    {
        var beforeTheRename = ComposeDeclaring(declared, new DeclaredTerm("FormerName", FirstKindId));
        var afterTheRename = ComposeDeclaring(declared, new DeclaredTerm("NewName", FirstKindId));

        ComposedFor(afterTheRename, declared, FirstKindId)
            .Should().Be(ComposedFor(beforeTheRename, declared, FirstKindId));
    }

    [Fact]
    public void Stated_area_stays_on_the_site_and_measured_area_on_the_parcel()
    {
        var composed = Compose(WillowBend.Submission());

        var site = Thing(composed, composed.SiteId);
        site.Properties["statedAreaHectares"].Value.Should().Be(24.0);
        site.Properties.Should().NotContainKey("measuredAreaHectares",
            "the measured area belongs to the parcel that encloses it, not to the site");

        Thing(composed, composed.ParcelId!.Value).Properties["measuredAreaHectares"]
            .Value.Should().BeOfType<double>().Which.Should().BeApproximately(23.4, 0.01);
    }

    [Fact]
    public void The_site_holds_its_parcel_as_a_thing_of_its_own()
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Relationships.Should().ContainSingle(edge =>
            edge.Subject == composed.SiteId
            && edge.Predicate == WillowBend.HasPredicateId
            && edge.Target == composed.ParcelId!.Value);
    }

    // A study declaring its own computed outputs could name one no service writes. The archetype
    // declares every one of them, so a study that is the archetype resolves them through inheritance and
    // a declaration here could only disagree with it.
    [Fact]
    public void The_study_declares_no_property_of_its_own()
    {
        var composed = Compose(WillowBend.Submission());

        Thing(composed, composed.StudyId).Properties.Should().BeEmpty();
    }

    [Fact]
    public void Every_thing_a_submission_mints_is_its_archetype()
    {
        var composed = Compose(WillowBend.Submission());

        IsEdgeTo(composed, composed.SiteId, WillowBend.SiteArchetypeId).Should().BeTrue();
        IsEdgeTo(composed, composed.StudyId, WillowBend.SiteStudyArchetypeId).Should().BeTrue();
        IsEdgeTo(composed, composed.ParcelId!.Value, WillowBend.ParcelArchetypeId).Should().BeTrue();
    }

    [Fact]
    public void A_value_the_planner_has_not_given_is_absent_rather_than_zero()
    {
        var submission = WillowBend.Submission();
        var composed = Compose(submission with { Site = submission.Site! with { Population = null } });

        Thing(composed, composed.SiteId).Properties.Should().NotContainKey("population");
    }

    [Fact]
    public void A_submission_mints_a_record_of_its_own_arrival()
    {
        var composed = Compose(WillowBend.Submission());

        Record(composed).Properties["submissionId"].Value.Should().Be(WillowBend.SubmissionId);
        Record(composed).Properties["submittedAt"].Value.Should().Be(WillowBend.ArrivedAt);
        IsEdgeTo(composed, Record(composed).Id, WillowBend.SubmissionArchetypeId).Should().BeTrue();
    }

    // A promotion carries the group reachable from the site through `has` and `studies`, and takes with it
    // every relationship a member of that group asserts. The record is resolved after the copy has landed, so a
    // copy of it would read as waiting for ever — it reaches the site through neither predicate, and the
    // site does not assert the relationship that reaches it.
    [Fact]
    public void The_record_proposes_the_site_rather_than_holding_it()
    {
        var composed = Compose(WillowBend.Submission());
        var record = Record(composed);

        Relates(composed, record.Id, WillowBend.ProposesPredicateId, composed.SiteId).Should().BeTrue();
        Holds(composed, record.Id, composed.SiteId).Should().BeFalse();
        Relates(composed, composed.SiteId, WillowBend.StudiesPredicateId, record.Id).Should().BeFalse();
        composed.Fragment.Relationships.Should().NotContain(edge => edge.Target == record.Id,
            "nothing points at the record, so no group carrying another Thing can reach it");
    }

    // A wizard saves as the planner fills the form in and a fragment upserts, so a time written on every
    // save would record the last save rather than the arrival.
    [Fact]
    public void A_submission_posted_again_writes_no_arrival_time()
    {
        var composed = Compose(WillowBend.Submission(), arrivedAt: null);

        Record(composed).Properties.Should().ContainKey("submissionId").And.NotContainKey("submittedAt");
    }

    [Fact]
    public void The_record_of_one_submission_is_one_thing_however_often_it_is_posted()
    {
        var first = Compose(WillowBend.Submission(), WillowBend.ArrivedAt);
        var again = Compose(WillowBend.Submission(), arrivedAt: null);

        Record(again).Id.Should().Be(Record(first).Id);
    }

    [Fact]
    public void A_record_carries_no_disposition_when_it_arrives()
    {
        var composed = Compose(WillowBend.Submission());

        Record(composed).Properties.Keys.Should().BeEquivalentTo("submissionId", "submittedAt");
    }

    [Fact]
    public void The_same_submission_lands_on_the_same_things_every_time()
    {
        var first = Compose(WillowBend.Submission());
        var again = Compose(WillowBend.Submission());

        again.SiteId.Should().Be(first.SiteId);
        again.StudyId.Should().Be(first.StudyId);
        again.ParcelId.Should().Be(first.ParcelId);
    }

    [Fact]
    public void A_different_submission_lands_on_things_of_its_own()
    {
        var other = Compose(WillowBend.Submission() with { SubmissionId = "willow-bend-2026-09" });

        other.SiteId.Should().NotBe(Compose(WillowBend.Submission()).SiteId);
    }

    [Fact]
    public void The_boundary_is_stored_as_geojson_with_longitude_first_and_the_ring_closed()
    {
        var composed = Compose(WillowBend.Submission());

        var written = Thing(composed, composed.ParcelId!.Value).Properties["boundary"];
        written.TypeInfo.Should().Be(VosTypeNames.GeoJson,
            "the Parcel archetype declares the boundary as GeoJSON, and an instance writing text would "
            + "shadow that declaration with a weaker one");

        var boundary = (string)written.Value!;
        boundary.Should().StartWith("""{"type":"Polygon","coordinates":[[[-8.416519,39.4990248]""");
        boundary.Should().EndWith("""[-8.416519,39.4990248]]]}""");
    }

    [Fact]
    public void A_predicate_the_model_does_not_hold_is_carried_by_the_fragment()
    {
        var minted = new PredicateIdentity("studies", Guid.NewGuid(), Minted: true);

        var composed = SubmissionFragmentComposer.Compose(
            WillowBend.Submission(),
            WillowBend.KnownPredicates with { Studies = minted },
            WillowBend.KnownArchetypes,
            WillowBend.KnownVocabulary,
            WillowBend.ArrivedAt,
            elevation: null);

        composed.Fragment.Things.Should().Contain(thing => thing.Id == minted.Id && thing.Name == "studies");
    }

    [Fact]
    public void An_is_relationship_is_named_after_the_archetype_as_the_model_names_it()
    {
        var composed = SubmissionFragmentComposer.Compose(
            WillowBend.Submission(),
            WillowBend.KnownPredicates,
            WillowBend.KnownArchetypes with { Site = new DeclaredTerm("Locus", WillowBend.SiteArchetypeId) },
            WillowBend.KnownVocabulary,
            WillowBend.ArrivedAt,
            elevation: null);

        composed.Fragment.Relationships.Single(edge => edge.Target == WillowBend.SiteArchetypeId)
            .Name.Should().EndWith(" is Locus");
    }

    [Fact]
    public void The_composer_names_only_the_predicates_it_finds_by_name()
    {
        typeof(SubmissionFragmentComposer).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.Name.EndsWith("PredicateName", StringComparison.Ordinal))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Should().BeEquivalentTo(["has", "is"], "studies, proposes and servedAfter are found through their roles");
    }

    [Fact]
    public void The_composer_finds_is_by_the_name_the_platform_gives_it()
    {
        SubmissionFragmentComposer.IsPredicateName.Should().Be(PlatformPredicates.Is);
    }

    [Fact]
    public void A_predicate_the_model_holds_is_used_as_it_stands()
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Things.Should().NotContain(thing => thing.Id == WillowBend.StudiesPredicateId);
    }

    [Theory]
    [InlineData(null, "submissionId")]
    [InlineData("", "submissionId")]
    public void A_submission_without_an_identifier_is_refused(string? submissionId, string named)
    {
        var refusal = Refusal(WillowBend.Submission() with { SubmissionId = submissionId });

        refusal.Message.Should().Contain(named);
    }

    [Fact]
    public void A_submission_without_a_site_is_refused()
    {
        Refusal(WillowBend.Submission() with { Site = null }).Message.Should().Contain("'site'");
    }

    [Fact]
    public void A_site_without_a_name_is_refused()
    {
        var submission = WillowBend.Submission();

        Refusal(submission with { Site = submission.Site! with { Name = null } })
            .Message.Should().Contain("site.name");
    }

    [Fact]
    public void A_boundary_of_two_corners_is_refused()
    {
        var submission = WillowBend.Submission();
        var twoCorners = submission.Parcel! with { Boundary = [.. submission.Parcel.Boundary!.Take(2)] };

        Refusal(submission with { Parcel = twoCorners }).Message.Should().Contain("at least three");
    }

    [Fact]
    public void A_parcel_without_a_boundary_is_refused()
    {
        var submission = WillowBend.Submission();

        Refusal(submission with { Parcel = submission.Parcel! with { Boundary = null } })
            .Message.Should().Contain("parcel.boundary");
    }

    [Fact]
    public void A_boundary_source_outside_the_vocabulary_is_refused()
    {
        var submission = WillowBend.Submission();

        var refusal = Refusal(submission with { Parcel = submission.Parcel! with { BoundarySource = WillowBend.Word("drawn") } });

        refusal.Message.Should().Contain(WillowBend.Word("drawn-by-hand"),
            "the message has to name what would have been accepted, or a typo reads as provenance");
    }

    [Fact]
    public void A_parcel_without_a_boundary_source_is_refused()
    {
        var submission = WillowBend.Submission();

        Refusal(submission with { Parcel = submission.Parcel! with { BoundarySource = null } })
            .Message.Should().Contain("parcel.boundarySource");
    }

    private static SubmissionError Refusal(Submission submission) =>
        Assert.Throws<SubmissionError>(() => Compose(submission));

    // Coverage is walked from the site outwards through `isIn`, so a site related to no Place reaches no
    // Place, and every source reads as covering nowhere. That is indistinguishable from a model holding no
    // source at all: the run reports neither a resolved source nor an unresolved one, and a planner is told
    // nothing was found rather than that nothing was looked for.
    [Fact]
    public void The_site_is_related_to_the_root_place_so_a_covering_source_can_be_selected_for_it()
    {
        var composed = Compose(WillowBend.Submission());
        var site = Named(composed, "Willow Bend");

        Relates(composed, site.Id, WillowBend.IsInPredicateId, WillowBend.RootPlaceId).Should().BeTrue();
    }

    // A source covering the root covers every site, so one relationship is all a global source needs. Narrower
    // Places are not minted here: a country is an open set nobody enumerates, and `country` stays text.
    [Fact]
    public void No_place_is_created_for_the_country_the_submission_named()
    {
        var composed = Compose(WillowBend.Submission());

        composed.Fragment.Things.Should().NotContain(thing => thing.Name == "Portugal");
    }

    // The relationship is written once however the submission arrives again, the same rule every other relationship the
    // producer writes follows — a fragment upserts, so a second copy would be a second relationship to one Place.
    [Fact]
    public void The_site_reaches_the_root_place_exactly_once()
    {
        var composed = Compose(WillowBend.Submission());
        var site = Named(composed, "Willow Bend");

        composed.Fragment.Relationships
            .Count(edge => edge.Subject == site.Id && edge.Predicate == WillowBend.IsInPredicateId)
            .Should().Be(1);
    }

    [Fact]
    public void A_looked_up_centre_and_range_are_written_onto_the_site()
    {
        var composed = Compose(WillowBend.Submission(), new AnsweredElevation(32.0, 21.0, 43.0, null));
        var site = Named(composed, "Willow Bend");

        site.Properties["elevationMetres"].Should().Be(TypedValue.Written(VosTypeNames.Double, 32.0));
        site.Properties["elevationMinimumMetres"].Should().Be(TypedValue.Written(VosTypeNames.Double, 21.0));
        site.Properties["elevationMaximumMetres"].Should().Be(TypedValue.Written(VosTypeNames.Double, 43.0));
    }

    [Fact]
    public void A_centre_answered_with_half_a_range_is_written_alone()
    {
        var site = Named(Compose(WillowBend.Submission(), new AnsweredElevation(32.0, 21.0, null, null)), "Willow Bend");

        site.Properties["elevationMetres"].Should().Be(TypedValue.Written(VosTypeNames.Double, 32.0));
        site.Properties.Keys.Should().NotContain(["elevationMinimumMetres", "elevationMaximumMetres"]);
    }

    // A fragment upserts, so leaving the figures out keeps whatever the site already holds.
    [Fact]
    public void No_answer_writes_no_elevation_figure()
    {
        var composed = Compose(WillowBend.Submission(), elevation: null);
        var site = Named(composed, "Willow Bend");

        site.Properties.Keys.Should().NotContain(SiteElevationReader.Figures);
    }

    [Fact]
    public void The_figures_written_are_the_ones_read_back_to_decide_whether_to_look_up_again()
    {
        var composed = Compose(WillowBend.Submission(), new AnsweredElevation(32.0, 21.0, 43.0, null));
        var site = Named(composed, "Willow Bend");

        site.Properties.Keys.Should().Contain(SiteElevationReader.Figures);
        Named(composed, "Willow Bend Parcel-01").Properties.Keys.Should().Contain(SiteElevationReader.BoundaryProperty);
    }
}
