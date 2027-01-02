using System.Text.Json;
using Moq;
using Xunit;
using static vos.Taproot.Tests.BrokerAnswers;

namespace vos.Taproot.Tests;

// `submissions` — what has arrived, and what a reviewer does with it.
//
// The model these read is built from role bindings rather than names, so every fixture spells its archetypes
// and predicates differently from the shipped template. A handler that answered only to the shipped spelling
// would pass against a fixture that copied it and fail against a project that renamed one.
public class SubmissionsCommandHandlerTests
{
    private readonly Mock<MyceliumClient> _mycelium = new("https://localhost:7243") { CallBase = false };
    private readonly StringWriter _writer = new();

    private static readonly Guid ProposesId = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid ResolvedAsId = new("11111111-0000-0000-0000-000000000002");
    private static readonly Guid IsId = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid DispositionArchetypeId = new("11111111-0000-0000-0000-000000000004");
    private static readonly Guid RejectedId = new("11111111-0000-0000-0000-000000000005");
    private static readonly Guid PromotedId = SubmissionsCommandHandler.PromotedDispositionId;
    private static readonly Guid ChangeDeclinedId = new("11111111-0000-0000-0000-000000000006");
    private static readonly Guid SubmissionId = new("11111111-0000-0000-0000-000000000007");
    private static readonly Guid SiteId = new("11111111-0000-0000-0000-000000000008");
    private static readonly Guid BindsId = new("11111111-0000-0000-0000-00000000000c");

    // The role Things under the identifiers every model declares them by, each binding one Thing of the
    // fixture's own spelling.
    private static readonly object[] RoleThings =
    [
        Thing(SubmissionsCommandHandler.ProposedSiteRoleId, "proposedSite"),
        Thing(SubmissionsCommandHandler.DispositionArchetypeRoleId, "submissionDisposition"),
        Thing(SubmissionsCommandHandler.DispositionPredicateRoleId, "resolvedAs"),
        Thing(BindsId, "binds"),
    ];

    private static object ProposedSiteBinding() => Edge(SubmissionsCommandHandler.ProposedSiteRoleId, BindsId, ProposesId);

    private static object DispositionArchetypeBinding() =>
        Edge(SubmissionsCommandHandler.DispositionArchetypeRoleId, BindsId, DispositionArchetypeId);

    private static object DispositionPredicateBinding() =>
        Edge(SubmissionsCommandHandler.DispositionPredicateRoleId, BindsId, ResolvedAsId);

    private static object[] Bindings() => [ProposedSiteBinding(), DispositionArchetypeBinding(), DispositionPredicateBinding()];

    private static JsonElement Json(object shape) =>
        JsonSerializer.Deserialize<JsonElement>(JsonSerializer.Serialize(shape));

    private static object Thing(Guid id, string name, bool isArchetype = false) =>
        new { Id = id, Name = name, IsArchetype = isArchetype };

    private static object Edge(Guid subject, Guid predicate, Guid target) =>
        new { Id = Guid.NewGuid(), SubjectId = subject, PredicateId = predicate, TargetId = target };

    private static object Held(object value) => new { Value = value, IsInherited = false };

    // What a Thing gets from the archetype it `is`, which is what a real seeded model hands back.
    private static object Inherited(object value) => new { Value = value, IsInherited = true };

    // A model holding one submission. Its predicates and its disposition archetype are named
    // nothing like the shipped template's, because a reader finds them through their roles.
    private void AModelWithOneSubmission(Guid? disposition = null, DateTime? resolvedAt = null)
    {
        ThingsAre(
            Thing(ProposesId, "puts-forward"),
            Thing(ResolvedAsId, "decided"),
            Thing(IsId, "is"),
            Thing(DispositionArchetypeId, "Verdict", isArchetype: true),
            Thing(RejectedId, "binned"),
            Thing(PromotedId, "taken-on"),
            Thing(SubmissionId, "Willow Bend Submission"),
            Thing(SiteId, "Willow Bend"));

        List<object> edges =
        [
            .. Bindings(),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(RejectedId, IsId, DispositionArchetypeId),
            Edge(PromotedId, IsId, DispositionArchetypeId),
        ];
        if (disposition is { } decided) edges.Add(Edge(SubmissionId, ResolvedAsId, decided));
        RelationshipsAre([.. edges]);

        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Json(
            new Dictionary<string, object>
            {
                [RejectedId.ToString()] = new Dictionary<string, object> { ["daysBeforeColdStorage"] = Held(30) },
                [SubmissionId.ToString()] = SubmissionProperties(resolvedAt),
            }));
    }

    // Every model here declares the role Things; what each binds is the test's to say.
    private void ThingsAre(params object[] things) =>
        _mycelium.Setup(client => client.GetAllThingsAsync()).ReturnsAsync(Json(things.Concat(RoleThings).ToList()));

    private void RelationshipsAre(params object[] edges) =>
        _mycelium.Setup(client => client.GetAllRelationshipsAsync()).ReturnsAsync(Json(edges));

    private static Dictionary<string, object> SubmissionProperties(DateTime? resolvedAt)
    {
        var properties = new Dictionary<string, object>
        {
            ["submissionId"] = Held("willow-bend-2026-08"),
            ["submittedAt"] = Held("2026-08-22T09:30:00Z"),
        };
        if (resolvedAt is { } decided) properties["resolvedAt"] = Held(decided.ToString("O"));
        return properties;
    }

    private Task<bool> Run(string arg) =>
        CommandHandler.RunAsync(new SubmissionsCommandHandler(arg, _writer, _mycelium.Object).ExecuteAsync, _writer);

    [Fact]
    public async Task A_submission_nobody_has_decided_about_is_listed_as_waiting()
    {
        AModelWithOneSubmission();

        await Run("list");

        var output = _writer.ToString();
        Assert.Contains("willow-bend-2026-08", output);
        Assert.Contains("2026-08-22T09:30:00Z", output);
        Assert.Contains("waiting", output);
        Assert.Contains("Willow Bend", output);
    }

    // The disposition is displayed as the model spells it, not as this tool would.
    [Fact]
    public async Task A_submission_that_has_been_decided_about_is_listed_as_that_decision()
    {
        AModelWithOneSubmission(disposition: RejectedId);

        await Run("list");

        var output = _writer.ToString();
        Assert.Contains("binned", output);
        Assert.DoesNotContain("waiting", output);
    }

    // A template declares its proposed-site predicate by relating the two archetypes, so that relationship is
    // asserted through the same predicate every real submission is. Listed, it offers a reviewer a
    // decision over the model's own declaration.
    [Fact]
    public async Task The_declaration_a_model_makes_of_what_a_submission_is_is_not_listed_as_one()
    {
        var submissionArchetype = new Guid("11111111-0000-0000-0000-00000000000a");
        var siteArchetype = new Guid("11111111-0000-0000-0000-00000000000b");
        AModelWithOneSubmission();
        ThingsAre(
            Thing(ProposesId, "puts-forward"),
            Thing(ResolvedAsId, "decided"),
            Thing(IsId, "is"),
            Thing(DispositionArchetypeId, "Verdict", isArchetype: true),
            Thing(RejectedId, "binned"),
            Thing(PromotedId, "taken-on"),
            Thing(SubmissionId, "Willow Bend Submission"),
            Thing(SiteId, "Willow Bend"),
            Thing(submissionArchetype, "Arrival", isArchetype: true),
            Thing(siteArchetype, "Place", isArchetype: true));
        RelationshipsAre([
            .. Bindings(),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(RejectedId, IsId, DispositionArchetypeId),
            Edge(PromotedId, IsId, DispositionArchetypeId),
            Edge(submissionArchetype, ProposesId, siteArchetype),
        ]);

        await Run("list");

        var output = _writer.ToString();
        Assert.Contains("willow-bend-2026-08", output);
        Assert.DoesNotContain("Arrival", output);
        Assert.DoesNotContain("Place", output);
    }

    // What a Thing holds for a name its archetype declares comes back keyed by that archetype, so a
    // reader looking up the bare name finds nothing and every arrival reads as never recorded.
    [Fact]
    public async Task A_value_held_under_the_name_the_archetype_declares_it_by_is_read()
    {
        AModelWithOneSubmission();
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Json(
            new Dictionary<string, object>
            {
                [SubmissionId.ToString()] = new Dictionary<string, object>
                {
                    ["Arrival.submissionId"] = Held("willow-bend-2026-08"),
                    ["Arrival.submittedAt"] = Held("2026-08-22T09:30:00Z"),
                },
            }));

        await Run("list");

        var output = _writer.ToString();
        Assert.Contains("willow-bend-2026-08", output);
        Assert.Contains("2026-08-22T09:30:00Z", output);
    }

    [Fact]
    public async Task A_model_holding_no_submissions_says_so()
    {
        _mycelium.Setup(client => client.GetAllThingsAsync()).ReturnsAsync(Parse("[]"));
        _mycelium.Setup(client => client.GetAllRelationshipsAsync()).ReturnsAsync(Parse("[]"));
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Parse("{}"));

        await Run("list");

        Assert.Contains("No submissions in this model.", _writer.ToString());
    }

    // Which disposition is disposable is read off the model: the one naming a period after which a
    // submission goes. A tool holding the word "rejected" would answer nothing in a model that renamed it.
    [Fact]
    public async Task Rejecting_relates_the_submission_to_the_disposition_that_names_a_period()
    {
        AModelWithOneSubmission();

        await Run($"reject {SubmissionId}");

        _mycelium.Verify(client => client.CreateRelationshipAsync(SubmissionId, ResolvedAsId, RejectedId), Times.Once);
        Assert.Contains("binned", _writer.ToString());
    }

    [Fact]
    public async Task Rejecting_records_when_it_was_decided()
    {
        AModelWithOneSubmission();

        await Run($"reject {SubmissionId}");

        _mycelium.Verify(client => client.SetPropertyAsync(
            SubmissionId, "resolvedAt", "vos.DateTime", It.IsAny<object?>()), Times.Once);
    }

    [Fact]
    public async Task Deciding_relates_the_submission_to_the_disposition_named_and_records_when()
    {
        AModelWithOneSubmission();

        await Run("decide taken-on Willow Bend Submission");

        _mycelium.Verify(client => client.CreateRelationshipAsync(SubmissionId, ResolvedAsId, PromotedId), Times.Once);
        _mycelium.Verify(client => client.SetPropertyAsync(
            SubmissionId, "resolvedAt", "vos.DateTime", It.IsAny<object?>()), Times.Once);
        Assert.Contains("is now 'taken-on'", _writer.ToString());
    }

    [Fact]
    public async Task Deciding_as_a_disposition_the_model_does_not_hold_names_the_ones_it_does_and_writes_nothing()
    {
        AModelWithOneSubmission();

        await Run($"decide withdrawn {SubmissionId}");

        Assert.Contains("holds no disposition 'withdrawn'. It holds: binned, taken-on.", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Deciding_without_naming_a_submission_shows_what_it_needs()
    {
        AModelWithOneSubmission();

        await Run("decide taken-on");

        Assert.Contains("Usage: submissions decide", _writer.ToString());
    }

    [Fact]
    public async Task Deciding_about_a_submission_nothing_answers_to_writes_nothing()
    {
        AModelWithOneSubmission();

        await Run("decide taken-on nothing-by-that-name");

        Assert.Contains("No submission here answers to", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task A_submission_can_be_named_by_the_identifier_it_was_submitted_under()
    {
        AModelWithOneSubmission();

        await Run("reject willow-bend-2026-08");

        _mycelium.Verify(client => client.CreateRelationshipAsync(SubmissionId, ResolvedAsId, RejectedId), Times.Once);
    }

    [Fact]
    public async Task A_submission_named_in_another_case_is_not_the_one_named()
    {
        AModelWithOneSubmission();

        await Run("reject willow bend submission");

        Assert.Contains("No submission here answers to", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task A_name_no_submission_answers_to_is_refused_without_writing()
    {
        AModelWithOneSubmission();

        await Run("reject nothing-by-that-name");

        Assert.Contains("No submission here answers to", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    // Thing names are not unique, so a name can answer twice. Picking either would reject or promote a
    // submission the reviewer did not name.
    [Fact]
    public async Task A_name_two_submissions_answer_to_is_refused_without_writing()
    {
        var second = new Guid("11111111-0000-0000-0000-000000000009");
        AModelWithOneSubmission();
        ThingsAre(
            Thing(ProposesId, "puts-forward"),
            Thing(ResolvedAsId, "decided"),
            Thing(IsId, "is"),
            Thing(DispositionArchetypeId, "Verdict", isArchetype: true),
            Thing(RejectedId, "binned"),
            Thing(SubmissionId, "Willow Bend Submission"),
            Thing(second, "Willow Bend Submission"),
            Thing(SiteId, "Willow Bend"));
        RelationshipsAre([
            .. Bindings(),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(second, ProposesId, SiteId),
            Edge(RejectedId, IsId, DispositionArchetypeId),
        ]);

        await Run("reject Willow Bend Submission");

        Assert.Contains("does not say which", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Promoting_names_the_submission_and_the_promoted_disposition_beside_another_that_names_no_period()
    {
        ThingsAre(
            Thing(ProposesId, "puts-forward"),
            Thing(IsId, "is"),
            Thing(DispositionArchetypeId, "Verdict", isArchetype: true),
            Thing(ChangeDeclinedId, "change-turned-down"),
            Thing(PromotedId, "taken-on"),
            Thing(SubmissionId, "Willow Bend Submission"),
            Thing(SiteId, "Willow Bend"));
        RelationshipsAre([
            .. Bindings(),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(ChangeDeclinedId, IsId, DispositionArchetypeId),
            Edge(PromotedId, IsId, DispositionArchetypeId),
        ]);
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Parse("{}"));
        _mycelium.Setup(client => client.PromoteAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Parse("""{"modelId":"22222222-0000-0000-0000-000000000001"}"""));

        await Run($"promote {SubmissionId} project.seed.json has,studies Willow Bend");

        _mycelium.Verify(client => client.PromoteAsync(
            SubmissionId, "taken-on", It.Is<IReadOnlyList<string>>(followed => followed.Contains("has")),
            "project.seed.json", "Willow Bend"), Times.Once);
    }

    [Fact]
    public async Task Promoting_leaves_the_decision_and_its_time_to_the_route()
    {
        AModelWithOneSubmission();
        _mycelium.Setup(client => client.PromoteAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Parse("""{"modelId":"22222222-0000-0000-0000-000000000001"}"""));

        await Run($"promote {SubmissionId} project.seed.json has,studies Willow Bend");

        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        _mycelium.Verify(client => client.SetPropertyAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<object?>()), Times.Never);
    }

    [Fact]
    public async Task The_predicates_a_promotion_follows_can_be_named()
    {
        AModelWithOneSubmission();
        _mycelium.Setup(client => client.PromoteAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Parse("{}"));

        await Run($"promote {SubmissionId} project.seed.json holds,examines Willow Bend");

        _mycelium.Verify(client => client.PromoteAsync(
            SubmissionId, It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(followed =>
                followed.Contains("holds") && followed.Contains("examines") && followed.Count == 2),
            It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    // The dispositions are read under the archetype the role binds, whatever the archetype or its members
    // carry; nothing on a Thing says whether it is the archetype.
    [Fact]
    public async Task The_archetype_is_found_through_its_role_whatever_its_members_carry()
    {
        AModelWithOneSubmission();
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Json(
            new Dictionary<string, object>
            {
                [DispositionArchetypeId.ToString()] = new Dictionary<string, object> { ["colour"] = Held("grey") },
                [RejectedId.ToString()] = new Dictionary<string, object>
                {
                    ["colour"] = Inherited("grey"),
                    ["daysBeforeColdStorage"] = Held(30),
                },
                [PromotedId.ToString()] = new Dictionary<string, object> { ["colour"] = Inherited("grey") },
            }));

        await Run($"reject {SubmissionId}");

        Assert.Contains("Rejected:", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(SubmissionId, ResolvedAsId, RejectedId), Times.Once);
    }

    // A role bound twice is the ambiguity the reader exists to refuse.
    [Fact]
    public async Task A_model_binding_the_disposition_archetype_role_to_two_things_writes_nothing()
    {
        AModelWithOneSubmission();
        RelationshipsAre([
            .. Bindings(),
            Edge(SubmissionsCommandHandler.DispositionArchetypeRoleId, BindsId, SiteId),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(RejectedId, IsId, DispositionArchetypeId),
            Edge(PromotedId, IsId, DispositionArchetypeId),
        ]);

        await Run($"reject {SubmissionId}");

        Assert.Contains("no disposition that names a period", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    // A role the model binds to nothing declares no dispositions, and there is no archetype to gather
    // them under.
    [Fact]
    public async Task A_model_binding_the_disposition_archetype_role_to_nothing_writes_nothing()
    {
        AModelWithOneSubmission();
        RelationshipsAre(
            ProposedSiteBinding(),
            DispositionPredicateBinding(),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(RejectedId, IsId, DispositionArchetypeId),
            Edge(PromotedId, IsId, DispositionArchetypeId));

        await Run($"reject {SubmissionId}");

        Assert.Contains("no disposition that names a period", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    // A model holding submissions but no disposition that names a period has nothing a rejection could
    // mean. Saying so beats relating the submission to whichever disposition happened to be first.
    [Fact]
    public async Task A_model_declaring_no_disposable_disposition_refuses_a_rejection()
    {
        AModelWithOneSubmission();
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Json(
            new Dictionary<string, object>()));

        await Run($"reject {SubmissionId}");

        Assert.Contains("no disposition that names a period", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task A_model_that_holds_no_promoted_disposition_refuses_a_promotion_before_copying()
    {
        AModelWithOneSubmission();
        RelationshipsAre([
            .. Bindings(),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(ChangeDeclinedId, IsId, DispositionArchetypeId),
        ]);

        await Run($"promote {SubmissionId} project.seed.json has Willow Bend");

        Assert.Contains("does not hold the disposition Promoted", _writer.ToString());
        _mycelium.Verify(client => client.PromoteAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    // Binding the role to two predicates would leave a reader with two answers and no way to choose, so it
    // takes none.
    [Fact]
    public async Task Bug9067_A_model_binding_the_disposition_predicate_role_twice_writes_nothing_and_says_no_rejection_was_made()
    {
        AModelWithOneSubmission();
        var second = new Guid("11111111-0000-0000-0000-00000000000a");
        RelationshipsAre([
            .. Bindings(),
            Edge(SubmissionsCommandHandler.DispositionPredicateRoleId, BindsId, second),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(RejectedId, IsId, DispositionArchetypeId),
            Edge(PromotedId, IsId, DispositionArchetypeId),
        ]);

        var succeeded = await Run($"reject {SubmissionId}");

        Assert.False(succeeded);
        Assert.Equal("Error: This model binds no predicate to the role resolvedAs.\n", _writer.ToString());
        _mycelium.Verify(client => client.CreateRelationshipAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    private void PruneReturnsWhatItTook() =>
        _mycelium.Setup(client => client.PruneAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>()))
            .ReturnsAsync(Parse("""{"removed":[{"id":"11111111-0000-0000-0000-000000000007","name":"Willow Bend Submission"}]}"""));

    private void VerifyNothingWasPruned() =>
        _mycelium.Verify(client => client.PruneAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>()), Times.Never);

    [Fact]
    public async Task A_rejected_submission_whose_period_has_run_is_taken_out_of_the_model()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-31));
        PruneReturnsWhatItTook();

        await Run("dispose has,studies");

        _mycelium.Verify(client => client.PruneAsync(
            SubmissionId, It.IsAny<IReadOnlyList<string>>()), Times.Once);
    }

    // The walk starts at the record of the arrival rather than the site, because the record is intake's
    // own and a promotion deliberately leaves it behind. Everything the submission minted hangs off the
    // site, which is reached through the predicate the model marks.
    [Fact]
    public async Task Disposal_follows_the_predicates_it_is_given_and_the_one_reaching_the_site()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-31));
        PruneReturnsWhatItTook();

        await Run("dispose has,studies");

        _mycelium.Verify(client => client.PruneAsync(
            SubmissionId,
            It.Is<IReadOnlyList<string>>(followed =>
                followed.Contains("has") && followed.Contains("studies") && followed.Contains("puts-forward"))),
            Times.Once);
    }

    [Fact]
    public async Task A_rejected_submission_whose_period_has_not_run_is_left_where_it_is()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-3));

        await Run("dispose has,studies");

        VerifyNothingWasPruned();
        Assert.Contains("not yet due", _writer.ToString());
    }

    // The retention rule keeps a submission nobody has dealt with indefinitely, so waiting is never a
    // reason to clear one.
    [Fact]
    public async Task A_submission_nobody_has_decided_about_is_never_disposed_of()
    {
        AModelWithOneSubmission();

        await Run("dispose has,studies");

        VerifyNothingWasPruned();
    }

    // A disposition naming no period is kept, which is what makes `promoted` permanent.
    [Fact]
    public async Task A_submission_resolved_to_a_disposition_naming_no_period_is_never_disposed_of()
    {
        AModelWithOneSubmission(disposition: PromotedId, resolvedAt: DateTime.UtcNow.AddDays(-3650));

        await Run("dispose has,studies");

        VerifyNothingWasPruned();
    }

    // The period is measured from the decision, so a rejection carrying no instant cannot be judged due.
    // Clearing it anyway would take a submission on the strength of a value nobody wrote.
    [Fact]
    public async Task Bug9067_A_rejected_submission_with_no_recorded_decision_time_is_left_where_it_is_and_the_disposal_is_reported_failed()
    {
        AModelWithOneSubmission(disposition: RejectedId);

        var succeeded = await Run("dispose has,studies");

        Assert.False(succeeded);
        VerifyNothingWasPruned();
        Assert.Contains("no instant", _writer.ToString());
        Assert.EndsWith("Error: Not disposed of: Willow Bend Submission.\n", _writer.ToString());
    }

    // The period is the model's to name and this reads whatever it holds, so a period that is not a number
    // of days has to stop the submission going rather than be guessed at.
    [Fact]
    public async Task A_period_that_is_not_a_number_of_days_leaves_the_submission_where_it_is()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-31));
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Json(
            new Dictionary<string, object>
            {
                [RejectedId.ToString()] = new Dictionary<string, object>
                    { ["daysBeforeColdStorage"] = Held("a month or so") },
                [SubmissionId.ToString()] = SubmissionProperties(DateTime.UtcNow.AddDays(-31)),
            }));

        await Run("dispose has,studies");

        VerifyNothingWasPruned();
        Assert.Contains("not a number of days", _writer.ToString());
    }

    [Fact]
    public async Task A_decision_time_that_cannot_be_read_leaves_the_submission_where_it_is()
    {
        AModelWithOneSubmission(disposition: RejectedId);
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Json(
            new Dictionary<string, object>
            {
                [RejectedId.ToString()] = new Dictionary<string, object>
                    { ["daysBeforeColdStorage"] = Held(30) },
                [SubmissionId.ToString()] = new Dictionary<string, object>
                    { ["resolvedAt"] = Held("last Tuesday") },
            }));

        await Run("dispose has,studies");

        VerifyNothingWasPruned();
        Assert.Contains("no instant", _writer.ToString());
    }

    [Fact]
    public async Task Disposal_says_what_it_took()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-31));
        PruneReturnsWhatItTook();

        await Run("dispose has,studies");

        Assert.Contains("Willow Bend Submission", _writer.ToString());
    }

    [Fact]
    public async Task Disposal_with_the_preview_option_names_what_would_go_and_removes_nothing()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-31));
        _mycelium.Setup(client => client.ShowGroupAsync(SubmissionId, It.IsAny<IReadOnlyList<string>>()))
            .ReturnsAsync(Parse("""[{"id":"11111111-0000-0000-0000-000000000007","name":"Willow Bend Submission"}]"""));

        await Run("dispose has,studies --preview");

        VerifyNothingWasPruned();
        Assert.Contains("  Willow Bend Submission", _writer.ToString());
        Assert.Contains("Would take 1 submission(s) out of this model. Nothing was removed.", _writer.ToString());
    }

    // The pass adds the marked predicate to what the caller names, so a model marking none leaves it with
    // no way to reach what a submission minted. Pruning the record alone would leave the site behind.
    [Fact]
    public async Task A_model_binding_no_proposed_site_predicate_disposes_of_nothing()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-31));
        RelationshipsAre(
            DispositionArchetypeBinding(),
            DispositionPredicateBinding(),
            Edge(SubmissionId, ProposesId, SiteId),
            Edge(RejectedId, IsId, DispositionArchetypeId),
            Edge(SubmissionId, ResolvedAsId, RejectedId));

        await Run("dispose has,studies");

        VerifyNothingWasPruned();
        Assert.Contains("binds no predicate", _writer.ToString());
    }

    // The broker says what it took and this reports that rather than what it asked for, so an answer
    // carrying no such list has to leave the count alone rather than throw the pass away.
    [Fact]
    public async Task An_answer_that_says_nothing_about_what_went_still_counts_the_submission()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-31));
        _mycelium.Setup(client => client.PruneAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>()))
            .ReturnsAsync(Parse("{}"));

        await Run("dispose has,studies");

        Assert.Contains("Took 1 submission(s) out of this model.", _writer.ToString());
    }

    [Fact]
    public async Task Disposal_naming_no_predicates_says_what_it_needs()
    {
        AModelWithOneSubmission(disposition: RejectedId, resolvedAt: DateTime.UtcNow.AddDays(-31));

        await Run("dispose");

        VerifyNothingWasPruned();
        Assert.Contains("Usage: submissions dispose", _writer.ToString());
    }

    [Fact]
    public async Task A_subcommand_it_does_not_know_shows_what_it_can_do()
    {
        AModelWithOneSubmission();

        await Run("archive everything");

        Assert.Contains("Submission review commands:", _writer.ToString());
    }

    // A broker that refuses says why, and an operator has to see it rather than a silent no-op.
    [Fact]
    public async Task A_refusal_from_the_broker_is_reported()
    {
        AModelWithOneSubmission();
        _mycelium.Setup(client => client.PromoteAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new HttpRequestException("the project model cannot answer 'Site'"));

        await Run($"promote {SubmissionId} project.seed.json has Willow Bend");

        Assert.Contains("Error:", _writer.ToString());
    }

    [Fact]
    public async Task Rejecting_without_naming_a_submission_shows_what_it_needs()
    {
        AModelWithOneSubmission();

        await Run("reject");

        Assert.Contains("Usage: submissions reject", _writer.ToString());
    }

    [Fact]
    public async Task Promoting_without_a_template_and_a_name_shows_what_it_needs()
    {
        AModelWithOneSubmission();

        await Run($"promote {SubmissionId}");

        Assert.Contains("Usage: submissions promote", _writer.ToString());
        _mycelium.Verify(client => client.PromoteAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    // A model that never declared the vocabulary answers with no submissions rather than throwing, because
    // an operator pointed at the wrong model needs to be told that, not given a stack trace.
    [Fact]
    public async Task A_model_binding_no_predicate_lists_nothing()
    {
        _mycelium.Setup(client => client.GetAllThingsAsync())
            .ReturnsAsync(Parse($$"""[{"Id":"{{SubmissionId}}","Name":"Something"}]"""));
        _mycelium.Setup(client => client.GetAllRelationshipsAsync()).ReturnsAsync(Parse("[]"));
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Parse("{}"));

        await Run("list");

        Assert.Contains("No submissions in this model.", _writer.ToString());
    }

    // Every question the listing asks about a Thing — its name, and whether it is an archetype —
    // is asked while walking the submissions. The Things are held by identifier so each is one step;
    // searching the list instead would read the whole model once per submission, and the cost of listing
    // a queue would then grow with the number of Things standing beside it.
    [Fact]
    public void The_things_are_held_by_identifier_rather_than_searched_for()
    {
        var byIdentifier = ModelReading.ByIdentifier(Json(new[]
        {
            Thing(SubmissionId, "Willow Bend Submission"),
            Thing(SiteId, "Willow Bend"),
            Thing(DispositionArchetypeId, "Verdict", isArchetype: true),
        }));

        Assert.Equal(3, byIdentifier.Count);
        Assert.Equal("Willow Bend", byIdentifier[SiteId].GetProperty("Name").GetString());
    }

    // Searching the list answered with the first Thing under an identifier, so indexing does too.
    [Fact]
    public void A_repeated_identifier_answers_with_the_first_thing_under_it()
    {
        var byIdentifier = ModelReading.ByIdentifier(Json(new[]
        {
            Thing(SiteId, "the one the search found"),
            Thing(SiteId, "the one behind it"),
        }));

        Assert.Equal("the one the search found", byIdentifier[SiteId].GetProperty("Name").GetString());
    }

    // A model is mostly Things a reviewer never sees. The listing has to name its submissions and
    // leave out the declaration whatever else the model holds around them.
    [Fact]
    public async Task A_model_full_of_unrelated_things_still_lists_what_a_reviewer_waits_on()
    {
        AModelWithOneSubmission();
        var things = new List<object>
        {
            Thing(ProposesId, "puts-forward"),
            Thing(ResolvedAsId, "decided"),
            Thing(IsId, "is"),
            Thing(DispositionArchetypeId, "Verdict", isArchetype: true),
            Thing(RejectedId, "binned"),
            Thing(PromotedId, "taken-on"),
            Thing(SubmissionId, "Willow Bend Submission"),
            Thing(SiteId, "Willow Bend"),
        };
        for (var other = 0; other < 500; other++)
            things.Add(Thing(Guid.NewGuid(), $"a building nobody is reviewing {other}"));

        ThingsAre([.. things]);

        await Run("list");

        var output = _writer.ToString();
        Assert.Contains("willow-bend-2026-08", output);
        Assert.DoesNotContain("a building nobody is reviewing", output);
    }

    // Two archetypes declaring one name is the case the model itself refuses to answer, so the
    // reader has to refuse too rather than show whichever the broker serialised first.
    [Fact]
    public async Task A_name_inherited_from_two_archetypes_is_refused_rather_than_guessed_at()
    {
        AModelWithOneSubmission();
        _mycelium.Setup(client => client.GetAllPropertiesAsync(It.IsAny<string>())).ReturnsAsync(Json(
            new Dictionary<string, object>
            {
                [SubmissionId.ToString()] = new Dictionary<string, object>
                {
                    ["submissionId"] = Held("willow-bend-2026-08"),
                    ["Arrival.submittedAt"] = Inherited("2026-08-22T09:30:00Z"),
                    ["Intake.submittedAt"] = Inherited("2026-08-23T11:00:00Z"),
                },
            }));

        await Run("list");

        var output = _writer.ToString();
        Assert.Contains("Arrival.submittedAt", output);
        Assert.Contains("Intake.submittedAt", output);
        Assert.DoesNotContain("2026-08-22T09:30:00Z", output);
    }
}
