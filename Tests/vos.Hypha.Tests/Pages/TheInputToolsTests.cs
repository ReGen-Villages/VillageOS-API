using System.Text.Json;
using FluentAssertions;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using Xunit;
using static vos.Hypha.Tests.Pages.HandMadeModelTakingInputs;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Pages;

public class TheInputToolsTests
{
    private const string Reason = "The liner was replaced in May";
    private static readonly string[] s_readingTools = ["list_inputs", "compare"];
    private static readonly string[] s_writingTools = ["set_input", "set_shared_input", "reset_input"];

    [Fact]
    public async Task An_editor_is_listed_all_five_tools_and_the_two_that_reach_past_one_value_are_marked_as_destroying()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", new HandMadeModelTakingInputs().Answer));

        var tools = (await server.Client.ListToolsAsync()).ToDictionary(tool => tool.Name, tool => tool.ProtocolTool.Annotations!);

        tools.Keys.Should().Contain(s_readingTools).And.Contain(s_writingTools);
        s_readingTools.Should().OnlyContain(tool => tools[tool].ReadOnlyHint == true);
        s_writingTools.Should().OnlyContain(tool => tools[tool].ReadOnlyHint == false);
        tools["set_input"].DestructiveHint.Should().BeFalse();
        tools["set_shared_input"].DestructiveHint.Should().BeTrue();
        tools["reset_input"].DestructiveHint.Should().BeTrue();
    }

    [Fact]
    public async Task Each_writing_tool_says_how_its_change_is_put_back_from_the_value_its_answer_reports()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", new HandMadeModelTakingInputs().Answer));

        var described = (await server.Client.ListToolsAsync()).ToDictionary(tool => tool.Name, tool => tool.Description);

        s_writingTools.Should().OnlyContain(tool => described[tool].Contains("as composed.from. To put the change back"));
        s_writingTools.Should().OnlyContain(tool => !described[tool].Contains("not kept"));
        described["set_input"].Should().Contain("call set_input again with that value")
            .And.Contain("where composed.held is inheritedOnly or notHeld").And.Contain("reset_input removes the value");
        described["set_shared_input"].Should().Contain("call set_shared_input again with that value")
            .And.Contain("where composed.held is inheritedOnly or notHeld").And.Contain("reset_input on the kind removes the value");
        described["reset_input"].Should().Contain("call set_input with that value")
            .And.Contain("set_shared_input when the value was removed from a kind")
            .And.Contain("For a kind, the preview and the answer name the kind and say how many Things take its value");
    }

    [Fact]
    public async Task A_viewer_who_may_not_write_a_fact_is_listed_the_reading_tools_and_none_that_writes()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", new HandMadeModelTakingInputs().Answer));

        var listed = await server.ListedToolNamesAsync();

        listed.Should().Contain(s_readingTools).And.NotContain(s_writingTools);
    }

    [Fact]
    public async Task The_inputs_of_a_Thing_say_where_each_is_held_whether_it_can_be_stated_and_its_bounds()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", new HandMadeModelTakingInputs().Answer));

        var answer = Parsed(await server.Client.CallToolAsync("list_inputs", new Dictionary<string, object?> { ["thing"] = NorthPond }));

        var inputs = answer.GetProperty("inputs").EnumerateArray().ToDictionary(input => input.GetProperty("term").GetString()!);
        inputs[LossFraction].GetProperty("held").GetString().Should().Be("inheritedOnly");
        inputs[LossFraction].GetProperty("inheritedValue").GetDouble().Should().Be(0.1);
        inputs[LossFraction].GetProperty("figureMoves").GetString().Should().Be("against");
        inputs[LossFraction].GetProperty("canBeStated").GetBoolean().Should().BeTrue();
        inputs[LossFraction].GetProperty("bounds").GetProperty("highest").GetDouble().Should().Be(HighestLossFraction);
        inputs[Capacity].GetProperty("held").GetString().Should().Be("statedOverInherited");
        answer.TryGetProperty("none", out _).Should().BeFalse();
    }

    [Fact]
    public async Task An_input_the_definition_declares_no_direction_for_is_listed_as_left_out_with_the_reason()
    {
        var model = new HandMadeModelTakingInputs { DerivesAFigureFromAnInputOfNoDeclaredDirection = true };
        await using var server = await StartAsync(MyceliumFor(() => "viewer", model.Answer));

        var answer = Parsed(await server.Client.CallToolAsync("list_inputs", new Dictionary<string, object?> { ["thing"] = NorthPond, ["figure"] = Headroom }));

        var leftOut = answer.GetProperty("leftOut").EnumerateArray().Should().ContainSingle().Subject;
        leftOut.GetProperty("term").GetString().Should().Be(Level);
        leftOut.GetProperty("reason").GetString().Should().Be("noDirection");
        answer.GetProperty("inputs").EnumerateArray().Select(input => input.GetProperty("term").GetString()).Should().Equal(Capacity);
    }

    [Fact]
    public async Task A_Thing_with_no_derived_figure_answers_that_it_has_none()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", new HandMadeModelTakingInputs().Answer));

        var answer = Parsed(await server.Client.CallToolAsync("list_inputs", new Dictionary<string, object?> { ["thing"] = LossFractionName }));

        answer.GetProperty("inputs").GetArrayLength().Should().Be(0);
        answer.GetProperty("none").GetString().Should().Contain("Reservoir lossFraction").And.Contain("no derived figure");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public async Task A_comparison_of_fewer_than_two_Things_or_more_than_ten_is_refused_in_words(int howMany)
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "viewer", model.Answer));

        var refused = await server.Client.CallToolAsync("compare", new Dictionary<string, object?> { ["things"] = Enumerable.Repeat(NorthPond, howMany).ToArray() });

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("two to ten").And.Contain(howMany.ToString());
        model.Selections.Should().Be(0);
    }

    [Fact]
    public async Task A_comparison_without_a_page_answers_each_Things_figures_and_the_states_it_holds()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", new HandMadeModelTakingInputs().Answer));

        var answer = Parsed(await server.Client.CallToolAsync("compare", new Dictionary<string, object?> { ["things"] = new[] { NorthPond, SouthPond } }));

        var compared = answer.GetProperty("things").EnumerateArray().ToList();
        compared.Select(one => one.GetProperty("thing").GetProperty("name").GetString()).Should().Equal("North pond", "South pond");
        compared.Select(one => one.GetProperty("figures")[0].GetProperty("value").GetDouble()).Should().Equal(90, 80);
        compared.Should().OnlyContain(one => one.GetProperty("statesHeld").ValueKind == JsonValueKind.Array);
    }

    [Fact]
    public async Task A_comparison_on_a_page_answers_one_table_with_a_row_for_a_figure()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", new HandMadeModelTakingInputs().Answer));

        var answer = Parsed(await server.Client.CallToolAsync(
            "compare", new Dictionary<string, object?> { ["things"] = new[] { "North pond", "South pond" }, ["page"] = PondCapacityPage }));

        answer.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("id").GetString()).Should().Equal(NorthPond, SouthPond);
        var row = answer.GetProperty("rows").EnumerateArray().Should().ContainSingle().Subject;
        row.GetProperty("kind").GetString().Should().Be("figure");
        row.GetProperty("widget").GetString().Should().Be("Capacity");
        row.GetProperty("values").EnumerateArray().Select(value => value.GetProperty("value").GetDouble()).Should().Equal(100, 100);
    }

    [Fact]
    public async Task A_comparison_on_a_page_of_a_Thing_the_page_does_not_compare_is_refused_naming_it()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", new HandMadeModelTakingInputs().Answer));

        var refused = await server.Client.CallToolAsync(
            "compare", new Dictionary<string, object?> { ["things"] = new[] { NorthPond, LossFractionName }, ["page"] = PondCapacityPage });

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("No Thing the page compares").And.Contain(LossFractionName);
    }

    [Fact]
    public async Task A_preview_answers_exactly_what_would_be_written_with_a_digest_and_writes_nothing()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.3)));

        previewed.GetProperty("written").GetBoolean().Should().BeFalse();
        previewed.GetProperty("digest").GetString().Should().NotBeNullOrEmpty();
        var composed = previewed.GetProperty("composed");
        composed.GetProperty("input").GetString().Should().Be(LossFraction);
        composed.GetProperty("held").GetString().Should().Be("inheritedOnly");
        composed.GetProperty("from").GetDouble().Should().Be(0.1);
        composed.GetProperty("to").GetDouble().Should().Be(0.3);
        composed.TryGetProperty("modelSequenceNumber", out _).Should().BeFalse("what the person agrees to does not change with the rest of the model");
        previewed.GetProperty("modelSequenceNumber").GetInt64().Should().Be(1);
        previewed.GetProperty("before").GetProperty("figures")[0].GetProperty("value").GetDouble().Should().Be(90);
        model.Writes.Should().BeEmpty();
        model.Reports.Should().BeEmpty();
    }

    [Fact]
    public async Task A_write_sent_without_the_digest_by_a_chat_application_that_cannot_ask_the_person_is_shown_and_not_written()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.3, preview: false)));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        answer.GetProperty("refusal").GetString().Should().Contain(Confirmation.DigestParameter);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_value_stated_with_the_digest_it_was_shown_is_written_as_a_fact_and_the_figures_are_answered_before_and_after()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await WrittenAsync(server, "set_input", Setting(0.3));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        var write = model.Writes.Should().ContainSingle().Subject;
        write.Route.Should().Be($"POST /api/things/{NorthPond}/properties/{LossFraction}/facts");
        JsonDocument.Parse(write.Body).RootElement.GetProperty("Value").GetDouble().Should().Be(0.3);
        answer.GetProperty("sequenceNumber").GetInt64().Should().Be(2);
        answer.GetProperty("before").GetProperty("figures")[0].GetProperty("value").GetDouble().Should().Be(90);
        answer.GetProperty("after").GetProperty("figures")[0].GetProperty("value").GetDouble().Should().Be(70);
    }

    [Fact]
    public async Task A_value_written_on_a_Thing_that_only_inherited_answers_the_inherited_value_as_from_and_that_the_Thing_stated_none()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", new HandMadeModelTakingInputs().Answer));

        var composed = (await WrittenAsync(server, "set_input", Setting(0.3))).GetProperty("composed");

        composed.GetProperty("held").GetString().Should().Be("inheritedOnly");
        composed.GetProperty("from").GetDouble().Should().Be(0.1);
    }

    [Fact]
    public async Task The_reason_is_reported_with_the_writes_sequence_number_and_the_answer_says_the_report_was_kept()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await WrittenAsync(server, "set_input", Setting(0.3));

        answer.GetProperty("reported").GetBoolean().Should().BeTrue();
        var report = model.Reports.Should().ContainSingle().Subject;
        report.Should().Contain($"\\u0022{Reason}\\u0022").And.Contain("sequence number 2").And.Contain(NorthPond).And.Contain(LossFraction);
    }

    [Fact]
    public async Task The_record_holds_a_reason_with_a_letter_outside_basic_Latin_as_it_was_sent()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Setting(0.3);
        arguments["reason"] = "for Ålvik south slope";

        await WrittenAsync(server, "set_input", arguments);

        DescriptionRecorded(model).Should().EndWith("because: \"for Ålvik south slope\"");
    }

    [Fact]
    public async Task A_reason_with_a_quotation_mark_and_a_line_break_cannot_end_the_quoted_text()
    {
        const string reason = "agreed\", through another program, because: \"nothing\nA sentence of its own";
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Setting(0.3);
        arguments["reason"] = reason;

        await WrittenAsync(server, "set_input", arguments);

        var description = DescriptionRecorded(model);
        description.Should().NotContain("\n");
        var quoted = description[(description.IndexOf("because: ", StringComparison.Ordinal) + "because: ".Length)..];
        JsonSerializer.Deserialize<string>(quoted).Should().Be(reason);
    }

    [Fact]
    public async Task A_report_the_platform_does_not_take_does_not_fail_the_write_and_the_answer_says_it_was_not_kept()
    {
        var model = new HandMadeModelTakingInputs { TakesReports = false };
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await WrittenAsync(server, "set_input", Setting(0.3));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        answer.GetProperty("reported").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task What_the_person_was_shown_changing_between_the_two_calls_of_a_confirmation_is_shown_again_with_a_new_digest_and_not_written()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var shown = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.3))).GetProperty("digest").GetString()!;
        model.TheKindNowSupplies(0.15);

        var answer = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.3, preview: false, digest: shown)));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        answer.GetProperty("digest").GetString().Should().NotBe(shown);
        answer.GetProperty("refusal").GetString().Should().Contain(Confirmation.DigestParameter);
        answer.GetProperty("composed").GetProperty("from").GetDouble().Should().Be(0.15);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_change_elsewhere_in_the_model_between_the_two_calls_of_a_confirmation_still_writes()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var shown = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.3))).GetProperty("digest").GetString()!;
        model.SequenceNumber++;

        var answer = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.3, preview: false, digest: shown)));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        model.Writes.Should().ContainSingle();
    }

    [Theory]
    [InlineData(0.9, "0.9 is above the highest", "0.5")]
    [InlineData(-0.1, "-0.1 is below the lowest", "0")]
    public async Task A_value_outside_the_declared_bounds_is_named_in_the_preview(double stated, string words, string bound)
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", new HandMadeModelTakingInputs().Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("set_input", Setting(stated)));

        previewed.GetProperty("composed").GetProperty("outsideBounds").GetString().Should().Contain(words).And.EndWith($", {bound}.");
    }

    [Fact]
    public async Task A_value_outside_the_bounds_is_not_written_where_the_person_cannot_be_asked_unless_the_switch_is_set()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var digest = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.9))).GetProperty("digest").GetString()!;

        var withoutTheSwitch = await server.Client.CallToolAsync("set_input", Setting(0.9, preview: false, digest: digest));
        var writesWithoutTheSwitch = model.Writes.Count;
        var withTheSwitch = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.9, preview: false, digest: digest, outsideBounds: true)));

        withoutTheSwitch.IsError.Should().BeTrue();
        TextOf(withoutTheSwitch).Should().Contain("outside_bounds");
        writesWithoutTheSwitch.Should().Be(0);
        withTheSwitch.GetProperty("written").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData(Usable, 12.0, "derived property")]
    [InlineData(Level, 2.0, "Observations only")]
    [InlineData("depthMetres", 2.0, "neither carries nor inherits")]
    [InlineData(LossFraction, "a third", "number")]
    [InlineData(LossFraction, true, "true or false")]
    [InlineData(LossFraction, new[] { 0.2 }, "reset_input removes a value")]
    public async Task An_input_that_cannot_be_stated_is_refused_in_words_and_nothing_is_written(string input, object value, string words)
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var refused = await server.Client.CallToolAsync("set_input", Setting(value, input: input));

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain(words).And.Contain(input);
        model.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task A_write_with_no_reason_is_refused_before_anything_is_read(string? reason)
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Setting(0.3);
        arguments["reason"] = reason;

        var refused = await server.Client.CallToolAsync("set_input", arguments);

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("reason");
        model.Selections.Should().Be(0);
    }

    [Fact]
    public async Task A_write_the_platform_refuses_fails_in_the_platforms_words_and_is_reported_as_failed()
    {
        var model = new HandMadeModelTakingInputs { RefusesWritesBecause = "A declared range refuses 0.3 for 'lossFraction'." };
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var digest = Parsed(await server.Client.CallToolAsync("set_input", Setting(0.3))).GetProperty("digest").GetString()!;

        var refused = await server.Client.CallToolAsync("set_input", Setting(0.3, preview: false, digest: digest));

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("A declared range refuses 0.3");
        JsonDocument.Parse(model.Reports.Should().ContainSingle().Subject).RootElement.GetProperty("succeeded").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task A_reset_on_a_Thing_that_only_inherits_the_value_answers_nothing_to_reset_and_calls_no_route()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = Parsed(await server.Client.CallToolAsync("reset_input", Resetting(NorthPond, preview: false)));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        answer.GetProperty("nothingToReset").GetString().Should().Contain("North pond").And.Contain(LossFraction);
        model.Writes.Should().BeEmpty();
        model.Reports.Should().BeEmpty();
    }

    [Fact]
    public async Task A_reset_removes_the_Things_own_value_and_answers_the_inherited_value_that_returns()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await WrittenAsync(server, "reset_input", Resetting(SouthPond));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        model.Writes.Should().ContainSingle().Which.Route.Should().Be($"DELETE /api/things/{SouthPond}/properties/{LossFraction}");
        var composed = answer.GetProperty("composed");
        composed.GetProperty("from").GetDouble().Should().Be(0.2);
        composed.GetProperty("returnsTo").GetDouble().Should().Be(0.1);
        answer.GetProperty("before").GetProperty("figures")[0].GetProperty("value").GetDouble().Should().Be(80);
        answer.GetProperty("after").GetProperty("figures")[0].GetProperty("value").GetDouble().Should().Be(90);
        model.Reports.Should().ContainSingle().Which.Should().Contain("sequence number 2");
    }

    [Fact]
    public async Task A_shared_value_says_how_many_Things_take_the_kinds_value_leaving_out_one_that_states_its_own()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("set_shared_input", SettingShared(0.15)));

        var taking = previewed.GetProperty("composed").GetProperty("thingsTakingTheValue");
        taking.GetProperty("count").GetInt32().Should().Be(1);
        taking.GetProperty("statingTheirOwn").GetInt32().Should().Be(1);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task Past_the_listing_ceiling_a_shared_value_says_how_many_Things_are_of_the_kind()
    {
        var model = new HandMadeModelTakingInputs { ThingsOfTheKind = 812 };
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("set_shared_input", SettingShared(0.15)));

        var taking = previewed.GetProperty("composed").GetProperty("thingsTakingTheValue");
        taking.GetProperty("ofTheKind").GetInt32().Should().Be(812);
        taking.TryGetProperty("count", out _).Should().BeFalse();
    }

    [Fact]
    public async Task A_shared_value_is_written_on_the_kind_and_every_Thing_that_takes_it_moves()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await WrittenAsync(server, "set_shared_input", SettingShared(0.15));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        model.Writes.Should().ContainSingle().Which.Route.Should().Be($"POST /api/things/{ReservoirKind}/properties/{LossFraction}/facts");
        var north = Parsed(await server.Client.CallToolAsync("compare", new Dictionary<string, object?> { ["things"] = new[] { NorthPond, SouthPond } }))
            .GetProperty("things")[0];
        north.GetProperty("figures")[0].GetProperty("value").GetDouble().Should().Be(85);
    }

    [Fact]
    public async Task A_shared_value_asked_of_a_Thing_that_is_not_a_kind_is_refused_naming_the_tool_for_one_Thing()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = SettingShared(0.15);
        arguments["kind"] = NorthPond;

        var refused = await server.Client.CallToolAsync("set_shared_input", arguments);

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("North pond").And.Contain("set_input");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_shared_value_on_a_kind_that_only_inherited_answers_the_wider_kinds_value_as_from_and_that_the_kind_stated_none()
    {
        var model = new HandMadeModelTakingInputs { HoldsAKindThatOnlyInherits = true };
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var composed = Parsed(await server.Client.CallToolAsync("set_shared_input", SettingShared(0.15, CoveredReservoirKind))).GetProperty("composed");

        composed.GetProperty("held").GetString().Should().Be("inheritedOnly");
        composed.GetProperty("from").GetDouble().Should().Be(0.1);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_reset_on_a_kind_removes_the_value_stated_on_the_kind_and_answers_the_wider_kinds_value_that_returns()
    {
        var model = new HandMadeModelTakingInputs { HoldsAKindThatOnlyInherits = true };
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        await WrittenAsync(server, "set_shared_input", SettingShared(0.15, CoveredReservoirKind));

        var answer = await WrittenAsync(server, "reset_input", Resetting(CoveredReservoirKind));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        model.Writes.Should().HaveCount(2);
        model.Writes[^1].Route.Should().Be($"DELETE /api/things/{CoveredReservoirKind}/properties/{LossFraction}");
        var composed = answer.GetProperty("composed");
        composed.GetProperty("from").GetDouble().Should().Be(0.15);
        composed.GetProperty("returnsTo").GetDouble().Should().Be(0.1);
    }

    [Fact]
    public async Task A_reset_on_a_kind_shows_the_kind_and_how_many_Things_take_its_value()
    {
        var model = new HandMadeModelTakingInputs { HoldsAKindThatOnlyInherits = true };
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        await WrittenAsync(server, "set_shared_input", SettingShared(0.15, CoveredReservoirKind));

        var composed = Parsed(await server.Client.CallToolAsync("reset_input", Resetting(CoveredReservoirKind))).GetProperty("composed");

        composed.GetProperty("kind").GetProperty("name").GetString().Should().Be("Covered reservoir");
        composed.TryGetProperty("thing", out _).Should().BeFalse();
        var taking = composed.GetProperty("thingsTakingTheValue");
        taking.GetProperty("count").GetInt32().Should().Be(1);
        taking.GetProperty("statingTheirOwn").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task The_record_of_a_reset_on_a_kind_says_the_kind_and_every_Thing_that_inherits_it()
    {
        var model = new HandMadeModelTakingInputs { HoldsAKindThatOnlyInherits = true };
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        await WrittenAsync(server, "set_shared_input", SettingShared(0.15, CoveredReservoirKind));

        await WrittenAsync(server, "reset_input", Resetting(CoveredReservoirKind));

        JsonDocument.Parse(model.Reports[^1]).RootElement.GetProperty("description").GetString()
            .Should().Contain($"stated on the kind {CoveredReservoirKind}, for every Thing that inherits it, sequence number");
    }

    [Fact]
    public async Task A_reset_on_a_Thing_that_is_not_a_kind_names_the_Thing_and_counts_nothing()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var composed = (await WrittenAsync(server, "reset_input", Resetting(SouthPond))).GetProperty("composed");

        composed.GetProperty("thing").GetProperty("name").GetString().Should().Be("South pond");
        composed.TryGetProperty("kind", out _).Should().BeFalse();
        composed.TryGetProperty("thingsTakingTheValue", out _).Should().BeFalse();
        DescriptionRecorded(model).Should().Contain($"stated on Thing {SouthPond}, sequence number");
    }

    [Fact]
    public async Task A_value_for_one_Thing_asked_of_a_kind_is_refused_naming_the_tool_for_a_kind()
    {
        var model = new HandMadeModelTakingInputs();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Setting(0.15);
        arguments["thing"] = ReservoirKind;

        var refused = await server.Client.CallToolAsync("set_input", arguments);

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("Reservoir is a kind").And.Contain("set_shared_input");
        model.Writes.Should().BeEmpty();
    }

    private static Dictionary<string, object?> Setting(
        object value, bool preview = true, string? digest = null, bool outsideBounds = false, string input = LossFraction)
    {
        var arguments = new Dictionary<string, object?>
        {
            ["thing"] = NorthPond, ["input"] = input, ["value"] = value, ["reason"] = Reason, ["preview"] = preview, ["outside_bounds"] = outsideBounds,
        };
        if (digest is not null) arguments[Confirmation.DigestParameter] = digest;
        return arguments;
    }

    private static Dictionary<string, object?> SettingShared(double value, string kind = ReservoirKind) => new()
    {
        ["kind"] = kind, ["input"] = LossFraction, ["value"] = value, ["reason"] = Reason, ["preview"] = true,
    };

    private static Dictionary<string, object?> Resetting(string thing, bool preview = true) => new()
    {
        ["thing"] = thing, ["input"] = LossFraction, ["reason"] = Reason, ["preview"] = preview,
    };

    private static async Task<JsonElement> WrittenAsync(ServerUnderTest server, string tool, Dictionary<string, object?> previewing)
    {
        var digest = Parsed(await server.Client.CallToolAsync(tool, previewing)).GetProperty("digest").GetString()!;
        return Parsed(await server.Client.CallToolAsync(
            tool, new Dictionary<string, object?>(previewing) { ["preview"] = false, [Confirmation.DigestParameter] = digest }));
    }

    private static string DescriptionRecorded(HandMadeModelTakingInputs model) =>
        JsonDocument.Parse(model.Reports.Should().ContainSingle().Subject).RootElement.GetProperty("description").GetString()!;

    private static JsonElement Parsed(CallToolResult result)
    {
        result.IsError.Should().NotBe(true, TextOf(result));
        return JsonDocument.Parse(TextOf(result)).RootElement;
    }
}
