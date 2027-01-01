using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

// Two steps calculate what a third saves. When the save finds that something they relied on has changed, or a restart
// lost what they proposed, they calculate again before it is saved.
public class CalculatingAgainTests
{
    private static readonly string[] OneRound = ["level", "draw", "save"];

    private static (TestGraphs.SaveFixture Drawing, FakeGateway Gateway, PipelineExecutor Executor) Arrange(
        Func<int, NodeCallResult> answerOfTheSave, bool secondProposes = true, bool secondMayBeCalledAgain = false,
        (string Name, object Value)[]? policyOfTheFirst = null, params (Role Kind, int Attempts)[] rules)
    {
        var drawing = TestGraphs.SavePipeline(secondProposes, secondMayBeCalledAgain, policyOfTheFirst ?? []);
        foreach (var (kind, attempts) in rules) drawing.Fixture.TriesAgain(drawing.Save, kind, (ModelNames.Attempts, attempts));
        var (saves, answers) = (0, 0);
        var gateway = new FakeGateway(drawing.Fixture.Build())
        {
            OnCall = (subdomain, _) => subdomain == "save"
                ? answerOfTheSave(Interlocked.Increment(ref saves))
                : Answering($"{subdomain} {Interlocked.Increment(ref answers)}"),
        };
        return (drawing, gateway, Running(gateway));
    }

    private static PipelineExecutor Running(FakeGateway gateway) => new(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock());

    private static NodeCallResult Answering(string value) => new(200, JsonSerializer.Serialize(new { result = "success", outputs = new { @out = value } }));

    private static NodeCallResult FailureOfKind(string kind) =>
        new(200, JsonSerializer.Serialize(new { result = "fail", error = $"failed as {kind}", kind }));

    private static JsonElement Seed() => JsonSerializer.SerializeToElement(new { seed = "world" });

    [Fact]
    public async Task A_save_that_finds_something_changed_has_the_steps_before_it_calculate_again_and_saves_what_they_answer_then()
    {
        var (drawing, gateway, executor) = Arrange(save => save == 1 ? FailureOfKind(FailureKinds.SomethingChanged) : Answering("saved"),
            rules: (PipelineRoles.SomethingChanged, 5));

        var result = await executor.RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.CalledSoFar().Should().Equal([.. OneRound, .. OneRound]);
        gateway.Envelopes.Where(sent => sent.Subdomain == "save").Select(sent => sent.Envelope.GetProperty("inputs").GetProperty("in").GetString())
            .Should().Equal("draw 2", "draw 4");
    }

    [Fact]
    public async Task Calculating_again_ends_when_the_attempts_of_that_kind_run_out()
    {
        var (drawing, gateway, executor) = Arrange(_ => FailureOfKind(FailureKinds.SomethingChanged), rules: (PipelineRoles.SomethingChanged, 2));

        var result = await executor.RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.CalledSoFar().Should().Equal([.. OneRound, .. OneRound]);
        gateway.AttemptsRecorded.Where(recorded => recorded.NodeId == drawing.Save.Id).Select(recorded => (recorded.Attempt.Number, recorded.Attempt.Kind))
            .Should().Equal((1, FailureKinds.SomethingChanged), (2, FailureKinds.SomethingChanged));
    }

    [Fact]
    public async Task A_save_that_is_not_reached_is_repeated_without_calculating_again()
    {
        var (drawing, gateway, executor) = Arrange(save => save == 1 ? FailureOfKind(FailureKinds.NotReached) : Answering("saved"),
            rules: [(PipelineRoles.NotReached, 3), (PipelineRoles.SomethingChanged, 3)]);

        await executor.RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        gateway.CalledSoFar().Should().Equal("level", "draw", "save", "save");
    }

    [Fact]
    public async Task Without_a_rule_for_what_has_changed_nothing_is_calculated_again()
    {
        var (drawing, gateway, executor) = Arrange(_ => FailureOfKind(FailureKinds.SomethingChanged), rules: (PipelineRoles.NotReached, 3));

        var result = await executor.RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.CalledSoFar().Should().Equal(OneRound);
    }

    [Fact]
    public async Task A_step_in_between_that_may_not_be_called_again_ends_the_run_with_that_reason()
    {
        var (drawing, gateway, executor) = Arrange(_ => FailureOfKind(FailureKinds.SomethingChanged), secondProposes: false,
            rules: (PipelineRoles.SomethingChanged, 5));

        var result = await executor.RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        gateway.CalledSoFar().Should().Equal(OneRound);
        result.Nodes.Single(node => node.Name == "Save").Error.Should().Contain("failed as somethingChanged").And.Contain("'Draw' may not be called again");
    }

    [Fact]
    public async Task A_step_in_between_that_may_be_called_again_is_called_again()
    {
        var (drawing, gateway, executor) = Arrange(save => save == 1 ? FailureOfKind(FailureKinds.SomethingChanged) : Answering("saved"),
            secondProposes: false, secondMayBeCalledAgain: true, rules: (PipelineRoles.SomethingChanged, 5));

        await executor.RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        gateway.CalledSoFar().Should().Equal([.. OneRound, .. OneRound]);
    }

    [Fact]
    public async Task Calculating_again_may_take_the_path_that_was_not_taken_before()
    {
        var (fixture, pipelineId) = TestGraphs.DecisionPipeline(acceptWhen: "outputs.out = 'store'");
        fixture.State(fixture.Get("DecideSvc"), ModelNames.ProposesWrites, true);
        fixture.State(fixture.Get("NotifySvc"), ModelNames.SavesProposals, true);
        fixture.TriesAgain(fixture.Get("Notify"), PipelineRoles.SomethingChanged, (ModelNames.Attempts, 5));
        var decided = 0;
        var gateway = new FakeGateway(fixture.Build())
        {
            OnCall = (subdomain, _) => subdomain switch
            {
                "decide" => Answering(++decided == 1 ? "store" : "give back"),
                "notify" => FailureOfKind(FailureKinds.SomethingChanged),
                _ => Answering("given back"),
            },
        };

        var result = await Running(gateway).RunAsync(pipelineId, Seed(), CancellationToken.None);

        gateway.CalledSoFar().Should().Equal("decide", "notify", "decide", "return");
        result.Success.Should().BeTrue();
        result.Nodes.Single(node => node.Name == "Notify").Status.Should().Be(RunStatus.NotTaken);
    }

    [Fact]
    public async Task A_step_that_runs_once_per_item_calculates_again_for_the_items_it_is_handed_then()
    {
        var drawing = TestGraphs.SavePipeline(secondProposes: true, secondMayBeCalledAgain: false);
        drawing.Fixture.State(drawing.Fixture.PortOf(drawing.Second, "in", "in"), ModelNames.Collection, true);
        drawing.Fixture.TriesAgain(drawing.Second, PipelineRoles.NotReached, (ModelNames.Attempts, 2));
        drawing.Fixture.TriesAgain(drawing.Save, PipelineRoles.SomethingChanged, (ModelNames.Attempts, 5));
        var (levels, saves) = (0, 0);
        var gateway = new FakeGateway(drawing.Fixture.Build())
        {
            OnCall = (subdomain, envelope) => subdomain switch
            {
                "level" => new(200, JsonSerializer.Serialize(new
                    { result = "success", outputs = new { @out = ++levels == 1 ? new[] { "north 1", "south 1" } : ["north 2", "south 2"] } })),
                "draw" => Answering($"drew {envelope.GetProperty("inputs").GetProperty("in").GetString()}"),
                _ => ++saves == 1 ? FailureOfKind(FailureKinds.SomethingChanged) : Answering("saved"),
            },
        };

        var result = await Running(gateway).RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Envelopes.Last(sent => sent.Subdomain == "save").Envelope.GetProperty("inputs").GetProperty("in").EnumerateArray()
            .Select(drawn => drawn.GetString()).Should().Equal("drew north 2", "drew south 2");
        gateway.AttemptsRecorded.Where(recorded => recorded.NodeId == drawing.Second.Id).Select(recorded => (recorded.Index, recorded.Attempt.Number))
            .Should().BeEquivalentTo([(0, 1), (1, 1), (0, 2), (1, 2)]);
    }

    [Fact]
    public async Task A_save_that_runs_once_per_item_ends_at_once_when_something_changed_and_has_nothing_calculated_again()
    {
        var drawing = TestGraphs.SavePipeline(secondProposes: true, secondMayBeCalledAgain: false);
        drawing.Fixture.State(drawing.Fixture.PortOf(drawing.Save, "in", "in"), ModelNames.Collection, true);
        drawing.Fixture.TriesAgain(drawing.Save, PipelineRoles.SomethingChanged, (ModelNames.Attempts, 5));
        var gateway = new FakeGateway(drawing.Fixture.Build())
        {
            OnCall = (subdomain, _) => subdomain switch
            {
                "draw" => new(200, JsonSerializer.Serialize(new { result = "success", outputs = new { @out = new[] { "north" } } })),
                "save" => FailureOfKind(FailureKinds.SomethingChanged),
                _ => Answering("level"),
            },
        };

        var result = await Running(gateway).RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.CalledSoFar().Should().Equal(OneRound);
        gateway.NodeStatuses.Should().NotContain(("Save", RunStatus.Trying));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_record_of_a_run_says_how_often_each_calculating_step_was_asked(bool withARetryPolicy)
    {
        var (drawing, gateway, executor) = Arrange(save => save == 1 ? FailureOfKind(FailureKinds.SomethingChanged) : Answering("saved"),
            policyOfTheFirst: withARetryPolicy ? [(ModelNames.Attempts, 1)] : null, rules: (PipelineRoles.SomethingChanged, 5));

        var result = await executor.RunAsync(drawing.PipelineId, Seed(), CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Records[(result.RunId, drawing.First.Id)].TimesAsked.Should().Be(2);
        gateway.Records[(result.RunId, drawing.Second.Id)].TimesAsked.Should().Be(2);
    }

    // What the record holds in place of a part that was proposed.
    private static Dictionary<string, JsonElement> ALostPart() =>
        new() { ["out"] = JsonSerializer.SerializeToElement(new { proposedThings = 1, proposedRelationships = 2 }) };

    private static Guid RecordedRun(TestGraphs.SaveFixture drawing, FakeGateway gateway, NodeRecord first, NodeRecord second, NodeRecord save)
    {
        var runId = Guid.NewGuid();
        gateway.Runs[runId] = (drawing.PipelineId, Seed());
        gateway.Records[(runId, drawing.In.Id)] = new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["seed"] = JsonSerializer.SerializeToElement("world") });
        gateway.Records[(runId, drawing.First.Id)] = first;
        gateway.Records[(runId, drawing.Second.Id)] = second;
        gateway.Records[(runId, drawing.Save.Id)] = save;
        return runId;
    }

    private static NodeRecord Calculated(Dictionary<string, JsonElement>? outputs = null) => new(RunStatus.Succeeded, outputs ?? ALostPart(), TimesAsked: 1);

    private static async Task CarriedOnToItsEndAsync(FakeGateway gateway, PipelineExecutor executor, Guid runId)
    {
        await executor.RecoverUnfinishedAsync();
        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
    }

    private static NodeRecord TriedOnce() => new(RunStatus.Trying, new Dictionary<string, JsonElement>(),
        [new AttemptRecord(1, DateTimeOffset.UtcNow.AddSeconds(-2), DateTimeOffset.UtcNow.AddSeconds(-1), RunStatus.Failed, "not reached", FailureKinds.NotReached)]);

    [Fact]
    public async Task A_restart_before_the_save_has_the_steps_calculate_again_and_saves_once()
    {
        var (drawing, gateway, executor) = Arrange(_ => Answering("saved"), rules: (PipelineRoles.NotReached, 3));
        var runId = RecordedRun(drawing, gateway, Calculated(), Calculated(), TriedOnce());

        await CarriedOnToItsEndAsync(gateway, executor, runId);

        gateway.RunStatusOf(runId).Should().Be(RunStatus.Succeeded);
        gateway.CalledSoFar().Should().Equal(OneRound);
        gateway.Records[(runId, drawing.First.Id)].TimesAsked.Should().Be(2);
        gateway.AttemptsRecorded.Where(recorded => recorded.NodeId == drawing.Save.Id).Select(recorded => recorded.Attempt.Number).Should().Equal(2);
    }

    [Fact]
    public async Task A_restart_while_the_first_step_calculates_again_has_the_second_calculate_again_too()
    {
        var (drawing, gateway, executor) = Arrange(_ => Answering("saved"), rules: (PipelineRoles.NotReached, 3));
        drawing.Fixture.State(drawing.Fixture.Get("LevelSvc"), ModelNames.MayBeCalledAgain, true);
        gateway.Graph = drawing.Fixture.Build();
        var runId = RecordedRun(drawing, gateway, new NodeRecord(RunStatus.Running, ALostPart(), TimesAsked: 2), Calculated(), TriedOnce());

        await CarriedOnToItsEndAsync(gateway, executor, runId);

        gateway.CalledSoFar().Should().Equal(OneRound);
        gateway.Records[(runId, drawing.First.Id)].TimesAsked.Should().Be(3);
    }

    [Fact]
    public async Task A_restart_after_the_save_calculates_nothing_again()
    {
        var (drawing, gateway, executor) = Arrange(_ => Answering("saved"));
        var runId = RecordedRun(drawing, gateway, Calculated(), Calculated(), Calculated(new() { ["out"] = JsonSerializer.SerializeToElement("saved") }));
        gateway.Records[(runId, drawing.Out.Id)] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());

        await CarriedOnToItsEndAsync(gateway, executor, runId);

        gateway.RunStatusOf(runId).Should().Be(RunStatus.Succeeded);
        gateway.CalledSoFar().Should().BeEmpty();
    }

    [Fact]
    public async Task A_restart_before_the_save_calls_nothing_again_when_no_proposal_was_lost()
    {
        var (drawing, gateway, executor) = Arrange(_ => Answering("saved"), rules: (PipelineRoles.NotReached, 3));
        Dictionary<string, JsonElement> nothingToSave = new() { ["out"] = JsonSerializer.SerializeToElement("booked already") };
        var runId = RecordedRun(drawing, gateway, Calculated(nothingToSave), Calculated(nothingToSave), TriedOnce());

        await CarriedOnToItsEndAsync(gateway, executor, runId);

        gateway.CalledSoFar().Should().Equal("save");
    }

    [Fact]
    public async Task A_restart_that_lost_a_proposal_ends_the_run_when_a_step_in_between_may_not_be_called_again()
    {
        var (drawing, gateway, executor) = Arrange(_ => Answering("saved"), secondProposes: false, rules: (PipelineRoles.NotReached, 3));
        var runId = RecordedRun(drawing, gateway, Calculated(), Calculated(), TriedOnce());

        await CarriedOnToItsEndAsync(gateway, executor, runId);

        gateway.CalledSoFar().Should().BeEmpty();
        gateway.RunError.Should().Contain("'Draw' may not be called again");
    }

    [Fact]
    public async Task A_restart_that_lost_a_proposal_ends_the_run_when_a_step_in_between_waits_for_its_Thing()
    {
        var (drawing, gateway, executor) = Arrange(_ => Answering("saved"), rules: (PipelineRoles.NotReached, 3));
        var runId = RecordedRun(drawing, gateway, Calculated(), new NodeRecord(RunStatus.Waiting, new Dictionary<string, JsonElement>()), TriedOnce());

        await CarriedOnToItsEndAsync(gateway, executor, runId);

        gateway.CalledSoFar().Should().BeEmpty();
        gateway.RunError.Should().Contain("'Draw' is waiting for its Thing");
    }

    [Fact]
    public async Task A_restart_part_way_through_the_items_of_a_step_calculates_the_finished_items_again_too()
    {
        var drawing = TestGraphs.SavePipeline(secondProposes: true, secondMayBeCalledAgain: true);
        drawing.Fixture.State(drawing.Fixture.PortOf(drawing.Second, "in", "in"), ModelNames.Collection, true);
        drawing.Fixture.TriesAgain(drawing.Save, PipelineRoles.NotReached, (ModelNames.Attempts, 3));
        var gateway = new FakeGateway(drawing.Fixture.Build())
        {
            OnCall = (subdomain, envelope) => subdomain switch
            {
                "level" => new(200, JsonSerializer.Serialize(new { result = "success", outputs = new { @out = new[] { "north", "south" } } })),
                "draw" => Answering($"drew {envelope.GetProperty("inputs").GetProperty("in").GetString()}"),
                _ => Answering("saved"),
            },
        };
        var halfDone = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>(),
            Items: [new NodeRecord(RunStatus.Succeeded, ALostPart(), Number: new ItemNumber(0, 2))]);
        var runId = RecordedRun(drawing, gateway, Calculated(), halfDone, TriedOnce());

        await CarriedOnToItsEndAsync(gateway, Running(gateway), runId);

        gateway.RunStatusOf(runId).Should().Be(RunStatus.Succeeded);
        gateway.Envelopes.Last(sent => sent.Subdomain == "save").Envelope.GetProperty("inputs").GetProperty("in").EnumerateArray()
            .Select(drawn => drawn.GetString()).Should().Equal("drew north", "drew south");
    }
}
