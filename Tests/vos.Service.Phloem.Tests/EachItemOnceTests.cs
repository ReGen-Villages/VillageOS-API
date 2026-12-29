using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

public class EachItemOnceTests
{
    private static readonly string[] FromA = ["North", "South"];
    private static readonly string[] FromB = ["South", "East"];

    private static (GraphFixture Fixture, Guid PipelineId) SitesOnTwoWires(bool eachItemOnce = true)
    {
        var drawing = TestGraphs.GatheredCollectionPipeline();
        if (eachItemOnce) TakesEachItemOnce(drawing.Fixture, "Gather", "items");
        return drawing;
    }

    private static void TakesEachItemOnce(GraphFixture fixture, string node, string port) =>
        fixture.Hold(fixture.PortOf(fixture.Get(node), port, "in"), "eachItemOnce", true);

    private static (FakeGateway Gateway, PipelineExecutor Executor) Arrange(
        (GraphFixture Fixture, Guid PipelineId) drawing, Func<string, JsonElement, Task<NodeCallResult>> answer, bool listedInReverse = false)
    {
        var graph = listedInReverse ? drawing.Fixture.BuildListedInReverse() : drawing.Fixture.Build();
        var gateway = new FakeGateway(graph) { OnCallAsync = answer };
        return (gateway, new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock()));
    }

    private static NodeCallResult Answering(object value) =>
        new(200, JsonSerializer.Serialize(new { result = "success", outputs = new { @out = value } }));

    private static Task<NodeCallResult> AnswerOf(string subdomain) => Task.FromResult(subdomain switch
    {
        "a" => Answering(FromA),
        "b" => Answering(FromB),
        _ => Answering("judged"),
    });

    private static List<(string Site, int Index)> Judged(FakeGateway gateway)
    {
        lock (gateway.Called)
            return gateway.Envelopes.Where(call => call.Subdomain == "gather")
                .Select(call => (call.Envelope.GetProperty("inputs").GetProperty("items").ToString(),
                    call.Envelope.GetProperty("index").GetInt32()))
                .OrderBy(call => call.Item2).ToList();
    }

    [Fact]
    public async Task Bug10701_A_site_on_several_wires_is_judged_once_and_every_site_keeps_its_place()
    {
        var drawing = SitesOnTwoWires();
        var (gateway, executor) = Arrange(drawing, (subdomain, _) => AnswerOf(subdomain));

        var result = await executor.RunAsync(drawing.PipelineId, default, CancellationToken.None);

        (result.Success, result.Error).Should().Be((true, (string?)null));
        Judged(gateway).Should().Equal(("North", 0), ("South", 1), ("East", 3));
        gateway.ItemRecordsOf("Gather").Should().Equal((0, 4), (1, 4), (3, 4));
    }

    [Fact]
    public async Task An_input_without_the_mark_still_receives_equal_items_twice()
    {
        var drawing = SitesOnTwoWires(eachItemOnce: false);
        var (gateway, executor) = Arrange(drawing, (subdomain, _) => AnswerOf(subdomain));

        await executor.RunAsync(drawing.PipelineId, default, CancellationToken.None);

        Judged(gateway).Should().Equal(("North", 0), ("South", 1), ("South", 2), ("East", 3));
    }

    [Fact]
    public async Task Items_are_equal_when_their_json_text_is()
    {
        var drawing = SitesOnTwoWires();
        var (gateway, executor) = Arrange(drawing, (subdomain, _) => Task.FromResult(subdomain switch
        {
            "a" => Answering(new object[] { new { id = "7" }, "7" }),
            "b" => Answering(new object[] { new { id = "7" }, 7, new { id = "8" } }),
            _ => Answering("judged"),
        }));

        await executor.RunAsync(drawing.PipelineId, default, CancellationToken.None);

        Judged(gateway).Select(call => call.Index).Should().Equal(0, 1, 3, 4);
    }

    [Fact]
    public async Task The_box_starts_once_and_only_after_every_step_wired_into_it_has_answered()
    {
        var drawing = SitesOnTwoWires();
        var b = new TaskCompletionSource<NodeCallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (gateway, executor) = Arrange(drawing, (subdomain, _) => subdomain == "b" ? b.Task : AnswerOf(subdomain));

        var running = executor.RunAsync(drawing.PipelineId, default, CancellationToken.None);
        await Settle.UntilAsync(() => gateway.CalledSoFar() is var called && called.Contains("a") && called.Contains("b"), "both steps are calling");
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));
        var judgedWhileBCalls = Judged(gateway);
        b.TrySetResult(Answering(FromB));
        await running;

        judgedWhileBCalls.Should().BeEmpty();
        gateway.NodeRunsPersisted.Count(written => written is { Item1: "Gather", Item2: null, Item3: RunStatus.Running }).Should().Be(1);
        Judged(gateway).Select(call => call.Site).Should().Equal("North", "South", "East");
    }

    [Fact]
    public async Task A_step_that_failed_does_not_hold_the_box_up()
    {
        var drawing = SitesOnTwoWires();
        var fixture = drawing.Fixture;
        var end = fixture.Get("GatherDemo end");
        var failures = fixture.Thing("end.failures", ("direction", "in"), ("type", "any"), ("portName", "failures"));
        fixture.Rel(failures, fixture.Get("is"), fixture.Get("Port"));
        fixture.Rel(end, fixture.Vocabulary.HoldsPort, failures);
        fixture.TakeOn(fixture.WireBetween(fixture.Get("A"), fixture.Get("error"), end, failures), fixture.Get("fail"));
        var (gateway, executor) = Arrange(drawing, (subdomain, _) => subdomain == "a"
            ? Task.FromResult(new NodeCallResult(200, """{"result":"fail","error":"the source refused"}"""))
            : AnswerOf(subdomain));

        await executor.RunAsync(drawing.PipelineId, default, CancellationToken.None);

        Judged(gateway).Should().Equal(("South", 0), ("East", 1));
    }

    [Fact]
    public async Task A_failed_call_is_repeated_for_its_own_site_alone()
    {
        var drawing = SitesOnTwoWires();
        drawing.Fixture.Hold(drawing.Fixture.Get("Gather"), "attempts", 3);
        drawing.Fixture.Hold(drawing.Fixture.Get("Gather"), "pauseMinutes", 0.001);
        var callsForSouth = 0;
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            subdomain == "gather" && envelope.GetProperty("inputs").GetProperty("items").GetString() == "South"
                && Interlocked.Increment(ref callsForSouth) == 1
                ? throw new HttpRequestException("the service is away")
                : AnswerOf(subdomain));

        var result = await executor.RunAsync(drawing.PipelineId, default, CancellationToken.None);

        result.Success.Should().BeTrue();
        Judged(gateway).Select(call => call.Site).Should().Equal("North", "South", "South", "East");
    }

    [Fact]
    public async Task An_input_taking_each_item_once_waits_for_its_whole_list()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline();
        TakesEachItemOnce(drawing.Fixture, "Record level", "in");
        var north = new TaskCompletionSource<NodeCallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
        {
            var reading = envelope.GetProperty("inputs").GetProperty("in").GetString()!;
            return subdomain == "check" && reading == "North" ? north.Task : Task.FromResult(Answering(reading == "East" ? "South" : reading));
        });
        int Calls(string subdomain) => gateway.CalledSoFar().Count(called => called == subdomain);

        var running = executor.RunAsync(drawing.PipelineId,
            JsonSerializer.SerializeToElement(new { readings = new[] { "North", "South", "East" } }), CancellationToken.None);
        await Settle.UntilAsync(() => Calls("check") == 3, "every reading is being checked");
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));
        var recordedWhileNorthIsChecked = Calls("record");
        north.TrySetResult(Answering("North"));
        await running;

        recordedWhileNorthIsChecked.Should().Be(0);
        Calls("record").Should().Be(2, "East was answered as South, which South had been already");
    }

    [Fact]
    public async Task Bug10701_A_gathered_list_is_in_one_order_however_the_broker_lists_the_relationships()
    {
        var drawing = SitesOnTwoWires(eachItemOnce: false);
        var (gateway, executor) = Arrange(drawing, (subdomain, _) => AnswerOf(subdomain), listedInReverse: true);

        await executor.RunAsync(drawing.PipelineId, default, CancellationToken.None);

        Judged(gateway).Should().Equal(("North", 0), ("South", 1), ("South", 2), ("East", 3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Bug10701_A_run_resumed_part_way_through_its_sites_skips_none_and_judges_none_twice(bool relationshipsNowListedInReverse)
    {
        var drawing = SitesOnTwoWires();
        var (gateway, executor) = Arrange(drawing, (subdomain, _) => AnswerOf(subdomain), relationshipsNowListedInReverse);
        var runId = StoppedAfterNorthWasJudged(gateway, drawing);

        await executor.RecoverUnfinishedAsync();

        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Succeeded);
        gateway.CalledSoFar().Should().OnlyContain(called => called == "gather");
        Judged(gateway).Should().Equal(("South", 1), ("East", 3));
        gateway.ItemRecordsOf("Gather").Should().Equal((1, 4), (3, 4));
    }

    private static Guid StoppedAfterNorthWasJudged(FakeGateway gateway, (GraphFixture Fixture, Guid PipelineId) drawing)
    {
        var runId = Guid.NewGuid();
        NodeRecord Answered(object value, ItemNumber? number = null) => new(RunStatus.Succeeded,
            new Dictionary<string, JsonElement> { ["out"] = JsonSerializer.SerializeToElement(value) }, Number: number);
        gateway.Runs[runId] = (drawing.PipelineId, JsonSerializer.SerializeToElement(new { }));
        gateway.Records[(runId, drawing.Fixture.Get("A").Id)] = Answered(FromA);
        gateway.Records[(runId, drawing.Fixture.Get("B").Id)] = Answered(FromB);
        var gather = drawing.Fixture.Get("Gather").Id;
        gateway.Records[(runId, gather)] = new NodeRecord(RunStatus.Running, new Dictionary<string, JsonElement>());
        gateway.RecordItem(runId, gather, Answered("judged", new ItemNumber(0, 4)));
        return runId;
    }
}
