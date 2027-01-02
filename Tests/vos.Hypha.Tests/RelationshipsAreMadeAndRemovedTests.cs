using System.Text.Json;
using FluentAssertions;
using Xunit;
using static vos.Hypha.Tests.AModelTakingChanges;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class RelationshipsAreMadeAndRemovedTests
{
    private readonly AModelTakingChanges _model = new();

    private static (string, object?)[] Relating(string subject, string predicate, string target) =>
        [("subject", subject), ("predicate", predicate), ("target", target)];

    private (string, object?)[] TheFlow(params (string, object?)[] added) =>
        [("relationship", _model.SpringFeedsReservoir.ToString()), ("property", "flow"), .. added];

    [Fact]
    public async Task A_relationship_whose_predicate_calls_a_service_is_shown_with_the_service_and_nothing_is_written()
    {
        await using var server = await _model.ServerAsync();

        var change = (await PreviewAsync(server, "relate", Relating("Gauge 1", "reads", "North reservoir"))).GetProperty("change");

        change.GetProperty("subject").GetProperty("name").GetString().Should().Be("Gauge 1");
        change.GetProperty("predicate").GetString().Should().Be("reads");
        change.GetProperty("target").GetProperty("name").GetString().Should().Be("North reservoir");
        change.GetProperty("calls").GetProperty("connection").GetString().Should().Be("Gauge connection");
        change.GetProperty("calls").GetProperty("service").GetString().Should().Be("Gauge service");
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_relationship_whose_predicate_calls_a_connection_without_a_service_is_shown_with_the_connection_and_no_service()
    {
        _model.DeclareAPredicateCallingAConnectionWithoutAService("surveys", "Survey connection");
        await using var server = await _model.ServerAsync();

        var change = (await PreviewAsync(server, "relate", Relating("Gauge 1", "surveys", "North reservoir"))).GetProperty("change");

        change.GetProperty("calls").GetProperty("connection").GetString().Should().Be("Survey connection");
        change.GetProperty("calls").GetProperty("service").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_relationship_agreed_to_is_written_and_answered_with_the_identifier_the_platform_gave_it()
    {
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(server, "relate", Relating("Gauge 1", "feeds", "North reservoir")));

        answer.GetProperty("change").TryGetProperty("calls", out _).Should().BeFalse("feeds calls no service");
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("POST", "/api/relationships"));
        sent.Body!["SubjectId"]!.GetValue<string>().Should().Be(_model.Gauge.ToString());
        sent.Body["PredicateId"]!.GetValue<string>().Should().Be(_model.Feeds.ToString());
        sent.Body["TargetId"]!.GetValue<string>().Should().Be(_model.Reservoir.ToString());
        answer.GetProperty("relationship").GetString().Should().Be(_model.IdentifierGiven.ToString());
    }

    [Fact]
    public async Task A_relationship_the_model_holds_already_is_answered_with_its_identifier_and_not_written()
    {
        await using var server = await _model.ServerAsync();

        var answer = await PreviewAsync(server, "relate", Relating("Spring 1", "feeds", "North reservoir"));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        answer.GetProperty("alreadyRelated").GetString().Should().Be(_model.SpringFeedsReservoir.ToString());
        answer.TryGetProperty("digest", out _).Should().BeFalse("there is nothing to agree to");
    }

    [Fact]
    public async Task A_relationship_to_be_removed_is_shown_with_its_ends_and_the_values_that_go_with_it()
    {
        _model.Hold(_model.SpringFeedsReservoir, "flow", "12", "vos.Double");
        _model.Hold(_model.SpringFeedsReservoir, "__CallState", "\"Completed\"", "vos.String");
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(server, "delete_relationship", ("relationship", _model.SpringFeedsReservoir.ToString())));

        var change = answer.GetProperty("change");
        change.GetProperty("subject").GetProperty("name").GetString().Should().Be("Spring 1");
        change.GetProperty("predicate").GetString().Should().Be("feeds");
        change.GetProperty("target").GetProperty("name").GetString().Should().Be("North reservoir");
        change.GetProperty("valuesThatGo").EnumerateObject().Select(value => (value.Name, value.Value.GetDouble())).Should().Equal(("flow", 12));
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("DELETE", $"/api/relationships/{_model.SpringFeedsReservoir}"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_record_the_platform_keeps_of_a_call_or_a_state_is_not_removed(bool ofACall)
    {
        var record = _model.Relate(_model.Spring, ofACall ? _model.CallRecord : _model.StateRecord, _model.Reservoir);
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, "delete_relationship", With([("relationship", record.ToString())]));

        refusal.Should().Contain("record");
        _model.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("relate", true)]
    [InlineData("relate", false)]
    [InlineData("create_thing", true)]
    [InlineData("create_thing", false)]
    public async Task A_record_of_a_call_or_a_state_is_made_by_the_platform_alone(string tool, bool ofACall)
    {
        var predicate = (ofACall ? _model.CallRecord : _model.StateRecord).ToString();
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, tool, With(tool == "relate"
            ? Relating("Spring 1", predicate, "North reservoir")
            : [("name", "Spring 2"), ("kind", "Spring"), ("relationships", new object[] { new { predicate, thing = "North reservoir" } })]));

        refusal.Should().Contain("records");
    }

    [Fact]
    public async Task A_relationships_value_agreed_to_is_written_and_the_earlier_one_is_answered()
    {
        _model.Hold(_model.SpringFeedsReservoir, "flow", "9.5", "vos.Double");
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(server, "set_relationship_value", TheFlow(("value", 12))));

        var change = answer.GetProperty("change");
        change.GetProperty("held").GetString().Should().Be("own");
        change.GetProperty("from").GetDouble().Should().Be(9.5);
        change.GetProperty("to").GetDouble().Should().Be(12);
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("PUT", $"/api/relationships/{_model.SpringFeedsReservoir}/properties"));
        sent.Body!["Name"]!.GetValue<string>().Should().Be("flow");
        sent.Body["Type"]!.GetValue<string>().Should().Be("vos.Double");
        sent.Body["Value"]!.GetValue<double>().Should().Be(12);
    }

    [Theory]
    [InlineData(true, "inheritedOnly")]
    [InlineData(false, "notHeld")]
    public async Task A_value_the_relationship_does_not_hold_itself_is_shown_so(bool inherited, string held)
    {
        if (inherited) _model.Hold(_model.SpringFeedsReservoir, "flow", "9.5", "vos.Double", inherited: true);
        await using var server = await _model.ServerAsync();

        var change = (await PreviewAsync(server, "set_relationship_value", TheFlow(("value", 12)))).GetProperty("change");

        change.GetProperty("held").GetString().Should().Be(held);
    }

    [Fact]
    public async Task A_relationships_value_of_another_kind_than_it_holds_is_refused_in_words()
    {
        _model.Hold(_model.SpringFeedsReservoir, "flow", "9.5", "vos.Double");
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, "set_relationship_value", With(TheFlow(("value", "a lot"))));

        refusal.Should().Contain("a number").And.Contain("text");
    }

    [Fact]
    public async Task A_relationships_value_agreed_to_be_removed_is_removed_and_answered()
    {
        _model.Hold(_model.SpringFeedsReservoir, "flow", "9.5", "vos.Double");
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(server, "delete_relationship_value", TheFlow()));

        answer.GetProperty("change").GetProperty("from").GetDouble().Should().Be(9.5);
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("DELETE", $"/api/relationships/{_model.SpringFeedsReservoir}/properties/flow"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_value_the_relationship_does_not_hold_itself_is_not_removed(bool inherited)
    {
        if (inherited) _model.Hold(_model.SpringFeedsReservoir, "flow", "9.5", "vos.Double", inherited: true);
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, "delete_relationship_value", With(TheFlow()));

        refusal.Should().Contain("flow").And.Contain("of its own");
    }

    [Theory]
    [InlineData("set_relationship_value")]
    [InlineData("delete_relationship_value")]
    public async Task What_the_platform_writes_about_a_call_is_neither_set_nor_removed(string tool)
    {
        _model.Hold(_model.SpringFeedsReservoir, "__CallState", "\"Failed\"", "vos.String");
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, tool, With(
        [
            ("relationship", _model.SpringFeedsReservoir.ToString()), ("property", "__CallState"),
            .. tool == "set_relationship_value" ? new (string, object?)[] { ("value", "Completed") } : [],
        ]));

        refusal.Should().Contain("platform");
    }

    [Theory]
    [InlineData("delete_relationship")]
    [InlineData("set_relationship_value")]
    [InlineData("delete_relationship_value")]
    public async Task A_relationship_that_touches_a_personal_detail_is_not_changed(string tool)
    {
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, tool, With(
        [
            ("relationship", _model.ContactOfTheSpring.ToString()),
            .. tool != "delete_relationship" ? new (string, object?)[] { ("property", "since") } : [],
            .. tool == "set_relationship_value" ? new (string, object?)[] { ("value", "spring") } : [],
        ]));

        refusal.Should().Contain("withheld").And.NotContain(ContactsAddress);
    }

    [Fact]
    public async Task A_personal_detail_is_not_related_to_anything()
    {
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, "relate", With(Relating("Spring 1", "feeds", _model.Contact.ToString())));

        refusal.Should().Contain("withheld").And.NotContain(ContactsAddress);
    }

    [Theory]
    [InlineData("delete_relationship")]
    [InlineData("set_relationship_value")]
    public async Task A_relationship_the_model_does_not_hold_is_refused_in_words(string tool)
    {
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, tool, With(
        [
            ("relationship", Guid.NewGuid().ToString()),
            .. tool == "set_relationship_value" ? new (string, object?)[] { ("property", "flow"), ("value", 12) } : [],
        ]));

        refusal.Should().Contain("No relationship");
    }

    [Fact]
    public async Task Each_tool_says_whether_it_destroys_and_none_is_offered_to_a_viewer()
    {
        string[] tools = ["relate", "delete_relationship", "set_relationship_value", "delete_relationship_value"];
        await using var server = await _model.ServerAsync();
        await using var forAViewer = await _model.ServerAsync("viewer");

        var marked = (await server.Client.ListToolsAsync()).Where(tool => tools.Contains(tool.Name))
            .ToDictionary(tool => tool.Name, tool => tool.ProtocolTool.Annotations!.DestructiveHint);

        marked.Should().BeEquivalentTo(new Dictionary<string, bool?>
        {
            ["relate"] = false, ["delete_relationship"] = true, ["set_relationship_value"] = true, ["delete_relationship_value"] = true,
        });
        (await forAViewer.ListedToolNamesAsync()).Should().NotContain(tools);
    }
}
