using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

public class ItemsGoOnByThemselvesTests
{
    private static readonly JsonElement Readings = JsonSerializer.SerializeToElement(new { readings = new[] { "North", "South", "East" } });

    private static NodeCallResult Echo(JsonElement envelope) =>
        new(200, $"{{\"result\":\"success\",\"outputs\":{{\"out\":{ItemOf(envelope).GetRawText()}}}}}");

    private static NodeCallResult Refuse() => new(200, "{\"result\":\"fail\",\"error\":\"reading refused\"}");

    private static JsonElement ItemOf(JsonElement envelope) => envelope.GetProperty("inputs").GetProperty("in");

    private static string ReadingOf(JsonElement envelope) => ItemOf(envelope).GetString()!;

    private static TaskCompletionSource<NodeCallResult> Held() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static (FakeGateway Gateway, PipelineExecutor Executor) Arrange(
        (GraphFixture Fixture, Guid PipelineId) drawing, Func<string, JsonElement, Task<NodeCallResult>> answer)
    {
        var gateway = new FakeGateway(drawing.Fixture.Build()) { OnCallAsync = answer };
        return (gateway, new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock()));
    }

    private static List<string> Called(FakeGateway gateway, string subdomain)
    {
        lock (gateway.Called)
            return gateway.Envelopes.Where(call => call.Subdomain == subdomain).Select(call => ReadingOf(call.Envelope)).ToList();
    }

    [Fact]
    public async Task An_item_that_answers_early_reaches_the_next_node_while_a_slower_item_is_still_calling()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline();
        var north = Held();
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            subdomain == "check" && ReadingOf(envelope) == "North" ? north.Task : Task.FromResult(Echo(envelope)));

        var running = executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);
        try
        {
            await Settle.UntilAsync(() => Called(gateway, "record").Contains("South"), "South reaches 'Record level' while North is still being checked");
        }
        finally
        {
            north.TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = "North" } })));
        }
        var result = await running;

        result.Success.Should().BeTrue();
        Called(gateway, "record").Should().BeEquivalentTo("North", "South", "East");
    }

    [Fact]
    public async Task No_item_of_a_node_set_to_fail_as_a_whole_goes_on_before_every_item_has_answered()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(onItemError: "fail");
        var north = Held();
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            subdomain == "check" && ReadingOf(envelope) == "North" ? north.Task : Task.FromResult(Echo(envelope)));

        var running = executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);
        await Settle.UntilAsync(() => Called(gateway, "check").Count == 3, "every reading is being checked");
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));
        var recordedWhileNorthIsChecked = Called(gateway, "record");
        north.TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = "North" } })));
        var result = await running;

        recordedWhileNorthIsChecked.Should().BeEmpty();
        result.Success.Should().BeTrue();
        Called(gateway, "record").Should().BeEquivalentTo("North", "South", "East");
    }

    [Fact]
    public async Task Items_meet_on_a_wire_that_carries_a_list_transform_so_it_sees_the_whole_list()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(listTransform: "$reverse($)");
        var north = Held();
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            subdomain == "check" && ReadingOf(envelope) == "North" ? north.Task : Task.FromResult(Echo(envelope)));

        var running = executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);
        await Settle.UntilAsync(() => Called(gateway, "check").Count == 3, "every reading is being checked");
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));
        var recordedWhileNorthIsChecked = Called(gateway, "record");
        north.TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = "North" } })));
        var result = await running;

        recordedWhileNorthIsChecked.Should().BeEmpty();
        result.Success.Should().BeTrue();
        gateway.Envelopes.Where(call => call.Subdomain == "record")
            .Select(call => (ReadingOf(call.Envelope), call.Envelope.GetProperty("index").GetInt32()))
            .Should().BeEquivalentTo([("East", 0), ("South", 1), ("North", 2)]);
    }

    [Fact]
    public async Task An_item_transform_reshapes_each_item_and_the_item_goes_on_while_a_slower_item_is_still_calling()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(itemTransform: "$ & \" checked\"");
        var north = Held();
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            subdomain == "check" && ReadingOf(envelope) == "North" ? north.Task : Task.FromResult(Echo(envelope)));

        var running = executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);
        try
        {
            await Settle.UntilAsync(() => Called(gateway, "record").Contains("South checked"), "South reaches 'Record level' reshaped while North is still being checked");
        }
        finally
        {
            north.TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = "North" } })));
        }
        var result = await running;

        result.Success.Should().BeTrue();
        Called(gateway, "record").Should().BeEquivalentTo("North checked", "South checked", "East checked");
    }

    [Fact]
    public async Task A_wire_carrying_both_transforms_reshapes_each_item_before_the_list_transform_sees_them_all()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(listTransform: "$reverse($)", itemTransform: "$ & \" checked\"");
        var (gateway, executor) = Arrange(drawing, (_, envelope) => Task.FromResult(Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Envelopes.Where(call => call.Subdomain == "record")
            .Select(call => (ReadingOf(call.Envelope), call.Envelope.GetProperty("index").GetInt32()))
            .Should().BeEquivalentTo([("East checked", 0), ("South checked", 1), ("North checked", 2)]);
    }

    private const string RefusingNorth = "$ = \"North\" ? $error(\"no shape for North\") : $";

    [Fact]
    public async Task An_item_whose_item_transform_fails_fails_by_itself_without_a_call_and_the_other_items_go_on()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(itemTransform: RefusingNorth);
        var (gateway, executor) = Arrange(drawing, (_, envelope) => Task.FromResult(Echo(envelope)));

        await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        Called(gateway, "record").Should().BeEquivalentTo("South", "East");
        gateway.NodeErrorsWritten.Should().Contain(("Record level", RunStatus.Failed, "Wire transform failed: D3137: no shape for North"));
    }

    [Fact]
    public async Task A_node_fed_items_that_meet_fails_without_a_call_when_an_item_transform_fails()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(listTransform: "$", itemTransform: RefusingNorth);
        var (gateway, executor) = Arrange(drawing, (_, envelope) => Task.FromResult(Echo(envelope)));

        await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        Called(gateway, "record").Should().BeEmpty();
        gateway.NodeErrorsWritten.Should().Contain(("Record level", RunStatus.Failed, "Wire transform failed: D3137: no shape for North"));
    }

    [Fact]
    public async Task An_item_transform_reshapes_each_item_of_a_list_answered_by_a_node_that_ran_once()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(readingsReachCheck: false, itemTransform: "$ & \" checked\"");
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) => Task.FromResult(subdomain == "check"
            ? new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":[\"North\",\"South\",\"East\"]}}")
            : Echo(envelope)));

        await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        Called(gateway, "record").Should().BeEquivalentTo("North checked", "South checked", "East checked");
    }

    [Fact]
    public async Task An_item_transform_sees_the_part_its_wire_picks_out_of_each_item()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(fromPath: "level", itemTransform: "$uppercase($)");
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) => Task.FromResult(subdomain == "check"
            ? new NodeCallResult(200, $"{{\"result\":\"success\",\"outputs\":{{\"out\":{{\"level\":\"{ReadingOf(envelope)} high\"}}}}}}")
            : Echo(envelope)));

        await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        Called(gateway, "record").Should().BeEquivalentTo("NORTH HIGH", "SOUTH HIGH", "EAST HIGH");
    }

    [Theory]
    [InlineData(TestGraphs.AlsoFillingRecordLevel.ASecondWire, false)]
    [InlineData(TestGraphs.AlsoFillingRecordLevel.AParameter, false)]
    [InlineData(TestGraphs.AlsoFillingRecordLevel.AChoice, false)]
    [InlineData(TestGraphs.AlsoFillingRecordLevel.Nothing, true)]
    public async Task Items_meet_where_the_next_node_takes_more_than_one_value_per_item(TestGraphs.AlsoFillingRecordLevel alsoFilling, bool checkAnswersAList)
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(alsoFilling: alsoFilling, checkAnswersAList: checkAnswersAList);
        var north = Held();
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            subdomain == "check" && ItemOf(envelope).GetString() == "North" ? north.Task : Task.FromResult(Echo(envelope)));
        var parameters = JsonSerializer.SerializeToElement(new { readings = new[] { "North", "South", "East" }, spare = "Spare" });

        var running = executor.RunAsync(drawing.PipelineId, parameters, CancellationToken.None);
        await Settle.UntilAsync(() => Called(gateway, "check").Count == 3, "every reading is being checked");
        await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(200));
        var recordedWhileNorthIsChecked = gateway.Envelopes.Count(call => call.Subdomain == "record");
        north.TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = "North" } })));
        await running;

        recordedWhileNorthIsChecked.Should().Be(0);
        gateway.Envelopes.Should().Contain(call => call.Subdomain == "record");
    }

    [Fact]
    public async Task A_list_answered_by_a_node_that_ran_once_reaches_the_next_node_as_items_numbered_afresh()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(readingsReachCheck: false);
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) => Task.FromResult(subdomain == "check"
            ? new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":[\"North\",\"South\",\"East\"]}}")
            : Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        result.Error.Should().BeNull();
        gateway.CalledSoFar().Count(called => called == "check").Should().Be(1);
        gateway.Envelopes.Where(call => call.Subdomain == "record")
            .Select(call => (ReadingOf(call.Envelope), call.Envelope.GetProperty("index").GetInt32()))
            .Should().BeEquivalentTo([("North", 0), ("South", 1), ("East", 2)]);
        gateway.ItemRecordsOf("Record level").Should().Equal((0, 3), (1, 3), (2, 3));
    }

    [Fact]
    public async Task An_item_going_on_by_itself_carries_the_part_its_wire_picks_out()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(fromPath: "level");
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) => Task.FromResult(subdomain == "check"
            ? new NodeCallResult(200, $"{{\"result\":\"success\",\"outputs\":{{\"out\":{{\"level\":\"{ReadingOf(envelope)} high\"}}}}}}")
            : Echo(envelope)));

        await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        Called(gateway, "record").Should().BeEquivalentTo("North high", "South high", "East high");
    }

    [Fact]
    public async Task A_node_set_to_fail_as_a_whole_that_failed_sends_on_only_its_failed_items()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(onItemError: "fail");
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            Task.FromResult(subdomain == "check" && ReadingOf(envelope) == "South" ? Refuse() : Echo(envelope)));

        await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        Called(gateway, "record").Should().BeEmpty();
        gateway.ItemRecordsOf("Tell operator").Should().Equal((1, 3));
    }

    [Fact]
    public async Task A_node_waiting_for_its_first_item_holds_no_calling_place_so_other_nodes_run_meanwhile()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(springPathBeside: true);
        var (spring, readings) = (Held(), Held());
        var gateway = new FakeGateway(drawing.Fixture.Build())
        {
            OnCallAsync = (subdomain, envelope) => subdomain switch
            {
                "spring" => spring.Task,
                "check" => readings.Task,
                _ => Task.FromResult(new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":\"level\"}}")),
            },
        };
        var executor = new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock(), maxConcurrency: 2);

        var running = executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);
        try
        {
            await Settle.UntilAsync(() => gateway.CalledSoFar().Count(called => called == "check") == 2, "two readings are being checked");
            await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(100));
            spring.TrySetResult(new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":\"spring\"}}"));
            await Settle.UntilAsync(() => gateway.CalledSoFar().Contains("level"), "'Read level' runs while the readings are still being checked");
        }
        finally
        {
            spring.TrySetResult(new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":\"spring\"}}"));
            readings.TrySetResult(new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":\"level\"}}"));
        }
        (await running).Success.Should().BeTrue();
    }

    // A fetch box calling every slice of a long history at once would leave the broker behind.
    [Fact]
    public async Task A_node_holding_one_item_at_once_calls_the_next_item_only_when_the_one_before_has_answered()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(checkItemsAtOnce: 1);
        var answers = new Dictionary<string, TaskCompletionSource<NodeCallResult>>
        {
            ["North"] = Held(), ["South"] = Held(), ["East"] = Held(),
        };
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            subdomain == "check" ? answers[ReadingOf(envelope)].Task : Task.FromResult(Echo(envelope)));

        var running = executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);
        try
        {
            foreach (var answered in new[] { 1, 2, 3 })
            {
                await Settle.UntilAsync(() => Called(gateway, "check").Count >= answered, $"reading {answered} is being checked");
                await Settle.BeforeAssertingAbsenceAsync(TimeSpan.FromMilliseconds(100));
                Called(gateway, "check").Should().HaveCount(answered, "a node holding one item at once calls no second item while one is unanswered");
                var reading = Called(gateway, "check")[answered - 1];
                answers[reading].TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = reading } })));
            }
        }
        finally
        {
            foreach (var (reading, answer) in answers)
                answer.TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = reading } })));
        }

        (await running).Success.Should().BeTrue();
    }

    [Fact]
    public async Task A_node_gathers_what_its_items_answered_in_item_order_whatever_order_they_answered_in()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline();
        var north = Held();
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) =>
            subdomain == "check" && ReadingOf(envelope) == "North" ? north.Task : Task.FromResult(Echo(envelope)));

        var running = executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);
        await Settle.UntilAsync(() => gateway.ItemRecordsOf("Record level").Count == 2, "South and East reach 'Record level' before North");
        north.TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = "North" } })));
        var result = await running;

        result.Nodes.Single(node => node.Name == "Record level").Outputs["out"].EnumerateArray().Select(reading => reading.GetString())
            .Should().Equal("North", "South", "East");
    }

    [Fact]
    public async Task A_node_fed_items_one_at_a_time_that_no_item_reaches_is_recorded_not_taken()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline();
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) => Task.FromResult(subdomain == "check" ? Refuse() : Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        result.Nodes.Single(node => node.Name == "Record level").Status.Should().Be(RunStatus.NotTaken);
        Called(gateway, "record").Should().BeEmpty();
        gateway.ItemRecordsOf("Tell operator").Should().BeEquivalentTo([(0, 3), (1, 3), (2, 3)]);
    }

    private static readonly JsonElement NoReadings = JsonSerializer.SerializeToElement(new { readings = Array.Empty<string>() });

    private static string StatusOf(PipelineRunResult result, string nodeName) => result.Nodes.Single(node => node.Name == nodeName).Status;

    private static List<string> InputsSentTo(FakeGateway gateway, string subdomain, string port)
    {
        lock (gateway.Called)
            return gateway.Envelopes.Where(call => call.Subdomain == subdomain)
                .Select(call => call.Envelope.GetProperty("inputs").GetProperty(port).GetRawText()).ToList();
    }

    [Theory]
    [InlineData("continue")]
    [InlineData("fail")]
    public async Task A_node_given_an_empty_list_succeeds_over_no_items_and_hands_an_empty_list_to_a_node_that_runs_once(string onItemError)
    {
        var drawing = TestGraphs.ResultPathsPipeline(perItem: true, onItemError: onItemError);
        var (gateway, executor) = Arrange((drawing.Fixture, drawing.PipelineId), (_, envelope) => Task.FromResult(Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, NoReadings, CancellationToken.None);

        (result.Success, result.Error).Should().Be((true, (string?)null));
        StatusOf(result, "Check reading").Should().Be(RunStatus.Succeeded);
        StatusOf(result, "Tell operator").Should().Be(RunStatus.NotTaken);
        InputsSentTo(gateway, "record", "in").Should().Equal("[]");
        gateway.CalledSoFar().Should().Equal("record");
    }

    [Theory]
    [InlineData("continue", "", "")]
    [InlineData("fail", "", "")]
    [InlineData("continue", "level", "$uppercase($)")]
    public async Task A_node_fed_the_items_of_one_that_ran_over_none_runs_over_none_too(string onItemError, string fromPath, string itemTransform)
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(onItemError, fromPath: fromPath, itemTransform: itemTransform);
        var (gateway, executor) = Arrange(drawing, (_, envelope) => Task.FromResult(Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, NoReadings, CancellationToken.None);

        (result.Success, result.Error).Should().Be((true, (string?)null));
        StatusOf(result, "Check reading").Should().Be(RunStatus.Succeeded);
        StatusOf(result, "Record level").Should().Be(RunStatus.Succeeded);
        StatusOf(result, "Tell operator").Should().Be(RunStatus.NotTaken);
        result.Result!.Value.GetProperty("Record level").GetRawText().Should().Be("[]");
        gateway.CalledSoFar().Should().BeEmpty();
    }

    [Fact]
    public async Task An_empty_list_answered_by_a_node_that_ran_once_has_the_next_node_run_over_no_items()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(readingsReachCheck: false);
        var (gateway, executor) = Arrange(drawing, (_, _) => Task.FromResult(new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":[]}}")));

        var result = await executor.RunAsync(drawing.PipelineId, NoReadings, CancellationToken.None);

        result.Success.Should().BeTrue();
        StatusOf(result, "Record level").Should().Be(RunStatus.Succeeded);
        gateway.CalledSoFar().Should().Equal("check");
    }

    [Fact]
    public async Task A_list_transform_is_given_the_empty_list_as_any_list()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(listTransform: "[$count($)]");
        var (gateway, executor) = Arrange(drawing, (_, envelope) => Task.FromResult(Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, NoReadings, CancellationToken.None);

        result.Success.Should().BeTrue();
        InputsSentTo(gateway, "record", "in").Should().Equal("0");
    }

    [Fact]
    public async Task A_list_transform_that_fails_on_the_empty_list_fails_the_node_it_feeds()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(listTransform: "$error(\"no reading to record\")");
        var (gateway, executor) = Arrange(drawing, (_, envelope) => Task.FromResult(Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, NoReadings, CancellationToken.None);

        result.Success.Should().BeFalse();
        gateway.NodeErrorsWritten.Should().Contain(("Record level", RunStatus.Failed, "Wire transform failed: D3137: no reading to record"));
        gateway.CalledSoFar().Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_node_that_ran_over_no_items_with_no_wire_taken_on_success_still_fails_the_run_naming_it(bool takenOnADecision)
    {
        var drawing = TestGraphs.ResultPathsPipeline(perItem: true, onItemError: "continue");
        drawing.Fixture.TakeOn(drawing.Fixture.Get("Check reading.p.out to Record level.p.in"),
            takenOnADecision ? drawing.Fixture.ChoiceOf(drawing.Check, "dry", "outputs.out = \"dry\"") : drawing.Fixture.Get("fail"));
        var (gateway, executor) = Arrange((drawing.Fixture, drawing.PipelineId), (_, envelope) => Task.FromResult(Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, NoReadings, CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Error.Should().Be("'Check reading' succeeded, and no success wire leaves it.");
        gateway.CalledSoFar().Should().BeEmpty();
    }

    [Theory]
    [InlineData(new string[0], new[] { "South" }, new[] { "\"South\"" })]
    [InlineData(new[] { "North" }, new string[0], new[] { "\"North\"" })]
    [InlineData(new string[0], new string[0], new string[0])]
    public async Task Lists_that_meet_give_the_next_node_the_items_of_those_that_hold_any(string[] a, string[] b, string[] gathered)
    {
        var drawing = TestGraphs.GatheredCollectionPipeline(sourcesRunPerItem: true);
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) => Task.FromResult(subdomain == "gather"
            ? new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":\"gathered\"}}")
            : Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, JsonSerializer.SerializeToElement(new { a, b }), CancellationToken.None);

        (result.Success, result.Error).Should().Be((true, (string?)null));
        StatusOf(result, "Gather").Should().Be(RunStatus.Succeeded);
        InputsSentTo(gateway, "gather", "items").Should().Equal(gathered);
    }

    [Fact]
    public async Task Calls_beside_copies_are_made_while_a_copy_still_waits_and_a_call_a_copy_hands_back_is_made_once()
    {
        var drawing = TestGraphs.FetchedBesideCopiesPipeline();
        var north = Held();
        var (gateway, executor) = Arrange(drawing, (subdomain, envelope) => subdomain switch
        {
            "record" => Task.FromResult(new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":\"recorded\"}}")),
            "copy" => ReadingOf(envelope) switch
            {
                "North" => north.Task,
                "South" => Task.FromResult(new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"call\":\"South\"}}")),
                _ => Task.FromResult(new NodeCallResult(200, "{\"result\":\"fail\",\"error\":\"refused\",\"outputs\":{\"call\":\"Spring\"}}")),
            },
            _ => Task.FromResult(Echo(envelope)),
        });

        var running = executor.RunAsync(drawing.PipelineId,
            JsonSerializer.SerializeToElement(new { calls = new[] { "East", "West" }, copies = new[] { "North", "South", "Spring" } }), CancellationToken.None);
        try
        {
            await Settle.UntilAsync(() => Called(gateway, "fetch").Count == 2, "both calls are made while North is still being copied");
        }
        finally
        {
            north.TrySetResult(new NodeCallResult(200, "{\"result\":\"success\",\"outputs\":{\"out\":\"North\"}}"));
        }
        var result = await running;

        (result.Success, result.Error).Should().Be((true, (string?)null));
        Called(gateway, "fetch").Should().BeEquivalentTo("East", "West");
        Called(gateway, "fetchagain").Should().BeEquivalentTo("South", "Spring");
        var recorded = JsonDocument.Parse(InputsSentTo(gateway, "record", "in").Should().ContainSingle().Subject).RootElement;
        recorded.GetProperty("fetched").EnumerateArray().Select(reading => reading.GetString()).Should().Equal("East", "West");
        recorded.GetProperty("copied").EnumerateArray().Select(reading => reading.GetString()).Should().Equal("North");
        recorded.GetProperty("fetchedAfterCopying").EnumerateArray().Select(reading => reading.GetString()).Should().Equal("South", "Spring");
    }

    [Fact]
    public async Task The_record_of_a_node_that_ran_over_no_items_says_so()
    {
        var drawing = TestGraphs.ResultPathsPipeline(perItem: true, onItemError: "continue");
        var (gateway, executor) = Arrange((drawing.Fixture, drawing.PipelineId), (_, envelope) => Task.FromResult(Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, NoReadings, CancellationToken.None);

        var record = await gateway.ReadRunRecordAsync(result.RunId, CancellationToken.None);
        record!.Nodes[drawing.Check.Id].Items.Should().NotBeNull().And.BeEmpty();
        record.Nodes[drawing.Record.Id].Items.Should().BeNull("it ran once");
    }

    [Theory]
    [InlineData("")]
    [InlineData("level")]
    public async Task A_run_carried_on_from_a_node_recorded_as_run_over_no_items_goes_on_over_none(string fromPath)
    {
        var drawing = TestGraphs.ItemsGoOnPipeline(fromPath: fromPath);
        var (gateway, executor) = Arrange(drawing, (_, envelope) => Task.FromResult(Echo(envelope)));
        var runId = Guid.NewGuid();
        var emptyList = JsonSerializer.SerializeToElement(Array.Empty<string>());
        var nothing = new Dictionary<string, JsonElement>();
        gateway.Runs[runId] = (drawing.PipelineId, NoReadings);
        gateway.Records[(runId, drawing.Fixture.Get("In").Id)] =
            new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["readings"] = emptyList });
        gateway.Records[(runId, drawing.Fixture.Get("Check reading").Id)] =
            new NodeRecord(RunStatus.Succeeded, new Dictionary<string, JsonElement> { ["out"] = emptyList }, Items: []);
        gateway.Records[(runId, drawing.Fixture.Get("Tell operator").Id)] = new NodeRecord(RunStatus.NotTaken, nothing);
        gateway.Records[(runId, drawing.Fixture.Get("Record level").Id)] = new NodeRecord(RunStatus.Trying, nothing);

        await executor.RecoverUnfinishedAsync();

        await Settle.UntilAsync(() => gateway.RunStatusOf(runId) is RunStatus.Succeeded or RunStatus.Failed, "the run carries on to its end");
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Succeeded);
        gateway.Records[(runId, drawing.Fixture.Get("Record level").Id)].Status.Should().Be(RunStatus.Succeeded);
        gateway.CalledSoFar().Should().BeEmpty();
    }

    [Fact]
    public async Task A_stop_starts_no_more_items_on_any_node()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline();
        var north = Held();
        var gateway = new FakeGateway(drawing.Fixture.Build())
        {
            OnCallAsync = (subdomain, envelope) =>
                subdomain == "check" && ReadingOf(envelope) == "North" ? north.Task : Task.FromResult(Echo(envelope)),
        };
        var executor = new PipelineExecutor(gateway, NullLogger<PipelineExecutor>.Instance, new ModelClock(), maxConcurrency: 1);
        var runId = Guid.NewGuid();

        var running = executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None, runId: runId);
        await Settle.UntilAsync(() => Called(gateway, "check").Contains("North"), "North is being checked while South and East wait their turn");
        var stopping = executor.StopAsync(Guid.NewGuid(), runId, Guid.NewGuid(), CancellationToken.None);
        north.TrySetResult(Echo(JsonSerializer.SerializeToElement(new { inputs = new { @in = "North" } })));
        await running;
        await stopping;

        Called(gateway, "check").Should().Equal("North");
        Called(gateway, "record").Should().BeEmpty();
        gateway.RunStatusOf(runId).Should().Be(RunStatus.Cancelled);
    }

    [Fact]
    public async Task An_item_keeps_its_number_on_every_node_it_reaches()
    {
        var drawing = TestGraphs.ItemsGoOnPipeline();
        var (gateway, executor) = Arrange(drawing, (_, envelope) =>
            Task.FromResult(ReadingOf(envelope) == "South" ? Refuse() : Echo(envelope)));

        var result = await executor.RunAsync(drawing.PipelineId, Readings, CancellationToken.None);

        result.Success.Should().BeTrue();
        gateway.Envelopes.Where(call => call.Subdomain == "record")
            .Select(call => (ReadingOf(call.Envelope), call.Envelope.GetProperty("index").GetInt32()))
            .Should().BeEquivalentTo([("North", 0), ("East", 2)]);
        gateway.ItemRecordsOf("Record level").Should().BeEquivalentTo([(0, 3), (2, 3)]);
    }
}
