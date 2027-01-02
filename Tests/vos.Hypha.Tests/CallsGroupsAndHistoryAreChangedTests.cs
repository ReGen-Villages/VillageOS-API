using System.Net;
using System.Text.Json;
using FluentAssertions;
using vos.Hypha.Registry;
using Xunit;
using static vos.Hypha.Tests.AModelTakingChanges;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class CallsGroupsAndHistoryAreChangedTests
{
    private readonly AModelTakingChanges _model = new();

    private static async Task<JsonElement> ShownAsync(ServerUnderTest server, string tool, params (string, object?)[] arguments) =>
        (await PreviewAsync(server, tool, arguments)).GetProperty("change");

    private static Task<string> RefusedAsync(ServerUnderTest server, string tool, params (string, object?)[] arguments) =>
        AskingATool.RefusalAsync(server, tool, With(arguments));

    private static (string, object?)[] TheHillside(params string[] predicates) => [("thing", "Hillside"), ("predicates", predicates)];

    private (string, object?)[] TheFlow(string mode, int? number = null) =>
        [("property", "flow"), ("thing", "Spring 1"), ("mode", mode), ("number", number)];

    private void TheSpringMeasuresItsFlow()
    {
        _model.Hold(_model.Spring, "flow", "4", "vos.Double");
        _model.KeepHistory(_model.Spring, "flow", "FullHistory");
    }

    [Theory]
    [InlineData(true, "Spring 1")]
    [InlineData(false, "Gauge 1")]
    public async Task A_failed_call_is_shown_with_its_service_its_error_and_its_attempts(bool startedByAState, string on)
    {
        var record = _model.HoldCall("Failed", startedByAState);
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "retry_call", ("record", record.ToString()));

        change.GetProperty("thing").GetProperty("name").GetString().Should().Be(on);
        change.GetProperty("connection").GetString().Should().Be("Gauge connection");
        change.GetProperty("service").GetString().Should().Be("Gauge service");
        change.GetProperty("lastError").GetString().Should().Be("the gauge did not answer");
        change.GetProperty("attempts").GetInt64().Should().Be(3);
        change.GetProperty("cannotBeUndone").GetBoolean().Should().BeTrue();
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_call_started_by_a_relationship_is_listed_with_the_name_of_its_service()
    {
        _model.HoldCall("Failed", startedByAState: false);
        await using var server = await _model.ServerAsync();

        var shown = JsonSerializer.SerializeToElement((await AskingATool.AskAsync(server, "show_calls", ("thing", "Gauge 1"))).StructuredContent);

        shown.GetProperty("calls")[0].GetProperty("service").GetProperty("name").GetString().Should().Be("Gauge service");
    }

    [Fact]
    public async Task A_call_agreed_to_is_sent_again_with_the_persons_reason()
    {
        var record = _model.HoldCall("Blocked");
        await using var server = await _model.ServerAsync();

        Parsed(await AgreedAsync(server, "retry_call", ("record", record.ToString()))).GetProperty("written").GetBoolean().Should().BeTrue();

        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("POST", $"/api/relationships/{record}/retry"));
        sent.Body!["reason"]!.GetValue<string>().Should().Be(WhyItChanges);
    }

    [Theory]
    [InlineData("Sent")]
    [InlineData("Completed")]
    public async Task A_call_that_neither_failed_nor_is_blocked_is_not_sent_again(string state)
    {
        var record = _model.HoldCall(state);
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "retry_call", ("record", record.ToString()))).Should().Contain(state).And.Contain("Failed or Blocked");
    }

    [Fact]
    public async Task Only_the_record_of_a_call_that_touches_no_personal_detail_is_sent_again()
    {
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "retry_call", ("record", _model.SpringFeedsReservoir.ToString()))).Should().Contain("records no service call");
        (await RefusedAsync(server, "retry_call", ("record", _model.ContactOfTheSpring.ToString()))).Should().Contain("personal detail");
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_group_is_shown_by_kind_with_the_predicates_followed_and_its_personal_details_only_counted()
    {
        var second = _model.Thing("Spring 2", _model.SpringKind);
        _model.Group.AddRange([_model.Hillside, _model.Spring, second, _model.Contact]);
        await using var server = await _model.ServerAsync();

        var preview = await PreviewAsync(server, "delete_group", TheHillside("contains", "lookedAfterBy"));

        var change = preview.GetProperty("change");
        change.GetProperty("count").GetInt32().Should().Be(4);
        change.GetProperty("predicatesFollowed").EnumerateArray().Select(each => each.GetString()).Should().Equal("contains", "lookedAfterBy");
        change.GetProperty("kinds").EnumerateArray().Select(each => (each.GetProperty("kind").GetString(), each.GetProperty("count").GetInt32()))
            .Should().Equal(("Spring", 2), (PersonalDetails.Withheld, 1));
        change.GetProperty("withoutAKind").GetInt32().Should().Be(1);
        change.GetProperty("things").EnumerateArray().Select(each => each.GetString()).Should().Equal("Hillside", "Spring 1", "Spring 2");
        change.GetProperty("personalDetails").GetInt32().Should().Be(1);
        change.GetProperty("cannotBeUndone").GetBoolean().Should().BeTrue();
        preview.ToString().Should().NotContain(ContactsAddress);
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_group_agreed_to_is_removed_as_exactly_the_Things_that_were_shown()
    {
        _model.Group.AddRange([_model.Hillside, _model.Spring]);
        await using var server = await _model.ServerAsync();

        Parsed(await AgreedAsync(server, "delete_group", TheHillside("contains"))).GetProperty("written").GetBoolean().Should().BeTrue();

        var sent = _model.Writes.Should().ContainSingle().Subject;
        sent.Path.Should().Be("/api/model/prune");
        sent.Body!["RootThingId"]!.GetValue<string>().Should().Be(_model.Hillside.ToString());
        sent.Body!["FollowedPredicateNames"]!.AsArray().Select(each => each!.GetValue<string>()).Should().Equal("contains");
        sent.Body!["Expected"]!.AsArray().Select(each => each!.GetValue<string>())
            .Should().BeEquivalentTo(_model.Hillside.ToString(), _model.Spring.ToString());
    }

    [Fact]
    public async Task A_group_larger_than_is_named_is_shown_again_when_a_Thing_that_was_not_named_is_another()
    {
        _model.Group.AddRange(Enumerable.Range(100, 60).Select(number => _model.Thing($"Spring {number}", _model.SpringKind)));
        await using var server = await _model.ServerAsync();
        var shown = await PreviewAsync(server, "delete_group", TheHillside("contains"));
        _model.Group[^1] = _model.Thing("Spring 159", _model.SpringKind);

        var answer = Parsed(await AskingATool.AskAsync(server, "delete_group",
            With(TheHillside("contains"), ("preview", false), ("confirm_digest", shown.GetProperty("digest").GetString()))));

        shown.GetProperty("change").GetProperty("things").GetArrayLength().Should().Be(50);
        shown.GetProperty("change").GetProperty("notNamed").GetInt32().Should().Be(10);
        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_group_that_changes_as_it_is_removed_stays_and_the_refusal_names_no_Thing_of_it()
    {
        _model.Group.AddRange([_model.Hillside, _model.Contact]);
        _model.Refusing = sent => sent.Path == "/api/model/prune"
            ? Json(_model.GroupShown().ToJsonString(), HttpStatusCode.Conflict)
            : null;
        await using var server = await _model.ServerAsync();

        var answer = await AgreedAsync(server, "delete_group", TheHillside("contains"));

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("no longer the one that was shown").And.NotContain(ContactsAddress);
    }

    [Fact]
    public async Task An_answer_that_is_not_marked_as_a_preview_is_told_as_a_group_that_may_be_gone()
    {
        _model.IgnoresThatAPreviewWasAskedFor = true;
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "delete_group", TheHillside("contains"))).Should().Contain("may have been removed");
    }

    [Fact]
    public async Task A_group_needs_a_predicate_to_follow()
    {
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "delete_group", TheHillside())).Should().Contain("delete_thing");
    }

    [Theory]
    [InlineData("RingBuffer", 100, "nothing is lost")]
    [InlineData("SampledByObservations", 10, "Of every 10 readings one is kept")]
    [InlineData("SampledByTime", 60, "in each 60 seconds")]
    [InlineData("CurrentOnly", null, "Only the value it has now is kept")]
    public async Task How_much_history_is_kept_is_shown_as_it_is_and_as_it_would_be_with_what_is_lost(string mode, int? number, string lost)
    {
        TheSpringMeasuresItsFlow();
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_history_kept", TheFlow(mode, number));

        change.GetProperty("from").GetProperty("mode").GetString().Should().Be("FullHistory");
        change.GetProperty("to").GetProperty("mode").GetString().Should().Be(mode);
        if (number is { } stated) change.GetProperty("to").GetProperty("number").GetInt32().Should().Be(stated);
        change.GetProperty("lost").GetString().Should().Contain(lost);
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_property_that_keeps_one_of_several_readings_is_shown_with_how_many_that_is()
    {
        _model.Hold(_model.Spring, "flow", "4", "vos.Double");
        _model.KeepHistory(_model.Spring, "flow", "SampledByObservations");
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_history_kept", TheFlow("CurrentOnly"));

        change.GetProperty("from").GetProperty("mode").GetString().Should().Be("SampledByObservations");
        change.GetProperty("from").GetProperty("number").GetInt32().Should().Be(10);
    }

    [Fact]
    public async Task Keeping_every_value_again_is_shown_with_what_was_not_kept_until_now_staying_lost()
    {
        _model.Hold(_model.Spring, "flow", "4", "vos.Double");
        _model.KeepHistory(_model.Spring, "flow", "CurrentOnly");
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_history_kept", TheFlow("FullHistory"));

        change.GetProperty("to").GetProperty("mode").GetString().Should().Be("FullHistory");
        change.GetProperty("lost").GetString().Should().Contain("not kept until now stay lost");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task How_much_history_is_kept_is_written_once_agreed_to_on_a_Thing_or_a_relationship(bool onAThing)
    {
        var holder = onAThing ? _model.Spring : _model.SpringFeedsReservoir;
        _model.Hold(holder, "flow", "4", "vos.Double");
        _model.KeepHistory(holder, "flow", "FullHistory");
        await using var server = await _model.ServerAsync();

        Parsed(await AgreedAsync(server, "set_history_kept",
            ("property", "flow"), (onAThing ? "thing" : "relationship", holder.ToString()), ("mode", "SampledByTime"), ("number", 60)))
            .GetProperty("written").GetBoolean().Should().BeTrue();

        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("PUT", $"/api/{(onAThing ? "things" : "relationships")}/{holder}/properties/flow/mode"));
        sent.Body!["Mode"]!.GetValue<string>().Should().Be("SampledByTime");
        sent.Body!["SampleSeconds"]!.GetValue<int>().Should().Be(60);
    }

    [Theory]
    [InlineData("FullHistory", null, "nothing to change")]
    [InlineData("RingBuffer", null, "needs a number")]
    [InlineData("SampledByTime", 0, "needs a number")]
    [InlineData("CurrentOnly", 5, "takes no number")]
    [InlineData("Forever", null, "FullHistory, RingBuffer, SampledByObservations, SampledByTime or CurrentOnly")]
    public async Task A_setting_that_changes_nothing_or_is_not_whole_is_refused(string mode, int? number, string why)
    {
        TheSpringMeasuresItsFlow();
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "set_history_kept", TheFlow(mode, number))).Should().Contain(why);
    }

    [Fact]
    public async Task How_much_history_is_kept_is_not_changed_for_an_inherited_or_a_missing_property()
    {
        _model.Hold(_model.Spring, "flow", "4", "vos.Double", inherited: true);
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "set_history_kept", TheFlow("CurrentOnly"))).Should().Contain("is inherited");
        (await RefusedAsync(server, "set_history_kept", ("property", "depth"), ("thing", "Spring 1"), ("mode", "CurrentOnly")))
            .Should().Contain("no property");
    }

    [Fact]
    public async Task Each_tool_that_changes_ranges_calls_groups_and_history_is_marked_as_destroying_and_not_offered_to_a_viewer()
    {
        string[] tools = ["set_range", "delete_range", "retry_call", "delete_group", "set_history_kept"];
        await using var server = await _model.ServerAsync();
        await using var forAViewer = await _model.ServerAsync("viewer");

        var destroying = (await server.Client.ListToolsAsync()).Where(tool => tool.ProtocolTool.Annotations!.DestructiveHint == true).Select(tool => tool.Name);

        destroying.Should().Contain(tools);
        (await forAViewer.ListedToolNamesAsync()).Should().NotContain(tools);
    }
}
