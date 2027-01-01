using System.Text.Json;
using FluentAssertions;
using Xunit;
using static vos.Hypha.Tests.AModelTakingChanges;

namespace vos.Hypha.Tests;

public class RangesAreSetAndRemovedTests
{
    private const string LowFlow = "Low flow";
    private const string BelowTwo = "flow < 2";
    private const string BelowThree = "flow < 3";

    private readonly AModelTakingChanges _model = new();

    private static (string, object?)[] OnTheThing(string thing, string range, string? condition = null) =>
        condition is null ? [("range", range), ("thing", thing)] : [("range", range), ("thing", thing), ("condition", condition)];

    private static IEnumerable<string?> Names(JsonElement change, string list) =>
        change.GetProperty(list).EnumerateArray().Select(each => each.GetString());

    private static async Task<JsonElement> ShownAsync(ServerUnderTest server, string tool, params (string, object?)[] arguments) =>
        (await PreviewAsync(server, tool, arguments)).GetProperty("change");

    private static Task<string> RefusedAsync(ServerUnderTest server, string tool, params (string, object?)[] arguments) =>
        AskingATool.RefusalAsync(server, tool, With(arguments));

    [Fact]
    public async Task A_condition_to_be_stated_on_a_kind_is_tried_and_the_Things_that_would_change_state_are_named()
    {
        var (second, third) = (_model.Thing("Spring 2", _model.SpringKind), _model.Thing("Spring 3", _model.SpringKind));
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        _model.Meets(_model.Spring, BelowTwo, BelowThree);
        _model.Meets(second, BelowThree);
        _model.Meets(third, BelowTwo);
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_range", OnTheThing("Spring", LowFlow, BelowThree));

        change.GetProperty("kind").GetProperty("name").GetString().Should().Be("Spring");
        change.GetProperty("held").GetString().Should().Be("own");
        change.GetProperty("from").GetString().Should().Be(BelowTwo);
        change.GetProperty("to").GetString().Should().Be(BelowThree);
        Names(change, "wouldEnter").Should().Equal("Spring 2");
        Names(change, "wouldLeave").Should().Equal("Spring 3");
        (change.GetProperty("tried").GetInt32(), change.GetProperty("ofThings").GetInt32()).Should().Be((3, 3));
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task No_more_than_twenty_Things_of_a_kind_are_tried_and_the_answer_says_of_how_many()
    {
        for (var number = 2; number <= 34; number++) _model.Thing($"Spring {number}", _model.SpringKind);
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_range", OnTheThing("Spring", LowFlow, BelowThree));

        (change.GetProperty("tried").GetInt32(), change.GetProperty("ofThings").GetInt32()).Should().Be((20, 34));
        _model.Judged.Should().HaveCount(20);
    }

    [Theory]
    [InlineData(BelowTwo)]
    [InlineData("flow < 9")]
    public async Task A_Thing_with_a_condition_of_its_own_for_the_range_is_not_named_when_the_kinds_condition_changes(string itsOwn)
    {
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        _model.HoldRange(_model.Spring, LowFlow, itsOwn);
        _model.Meets(_model.Spring, BelowThree);
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_range", OnTheThing("Spring", LowFlow, BelowThree));

        Names(change, "wouldEnter").Should().BeEmpty();
    }

    [Fact]
    public async Task A_Thing_that_takes_the_range_through_its_first_kind_is_not_named_when_its_second_kinds_condition_changes()
    {
        var hotSource = _model.Thing("Hot source");
        var geyser = _model.Thing("Geyser 1", _model.Thing("Geyser", hotSource));
        _model.Relate(geyser, _model.IsPredicate, _model.SpringKind);
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        _model.HoldRange(hotSource, LowFlow, "flow < 1");
        _model.Meets(geyser, BelowThree);
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_range", OnTheThing("Spring", LowFlow, BelowThree));

        Names(change, "wouldEnter").Should().BeEmpty("the platform follows the first kind stated, with all above it, before the next");
    }

    [Fact]
    public async Task A_condition_stated_over_an_inherited_one_says_from_which_kind_it_was_taken()
    {
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        _model.Meets(_model.Spring, BelowThree);
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_range", OnTheThing("Spring 1", LowFlow, BelowThree));

        change.GetProperty("held").GetString().Should().Be("inheritedOnly");
        change.GetProperty("inheritedFrom").GetString().Should().Be("Spring");
        change.GetProperty("from").GetString().Should().Be(BelowTwo);
        Names(change, "wouldEnter").Should().Equal("Spring 1");
    }

    [Fact]
    public async Task A_condition_agreed_to_is_written_and_the_earlier_one_answered()
    {
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(server, "set_range", OnTheThing("Spring", LowFlow, BelowThree)));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        answer.GetProperty("change").GetProperty("from").GetString().Should().Be(BelowTwo);
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("POST", $"/api/things/{_model.SpringKind}/ranges"));
        sent.Body!["Name"]!.GetValue<string>().Should().Be(LowFlow);
        sent.Body!["Criteria"]!.GetValue<string>().Should().Be(BelowThree);
        _model.Reported.Should().ContainSingle();
    }

    [Theory]
    [InlineData("Spring")]
    [InlineData("Spring 1")]
    public async Task The_connections_watching_the_state_are_named_with_the_service_each_calls(string on)
    {
        var waterSource = _model.Thing("Water source");
        _model.Relate(_model.SpringKind, _model.IsPredicate, waterSource);
        _model.DeclareRange(LowFlow, on == "Spring" ? waterSource : _model.SpringKind, watchedByTheGauge: true);
        await using var server = await _model.ServerAsync();

        var change = await ShownAsync(server, "set_range", OnTheThing(on, LowFlow, BelowThree));

        var mayStart = change.GetProperty("mayStart").EnumerateArray().Should().ContainSingle().Subject;
        mayStart.GetProperty("connection").GetString().Should().Be("Gauge connection");
        mayStart.GetProperty("service").GetString().Should().Be("Gauge service");
    }

    [Fact]
    public async Task A_connection_watching_a_state_of_the_same_name_on_another_kind_is_not_named()
    {
        _model.DeclareRange(LowFlow, _model.Hillside, watchedByTheGauge: true);
        await using var server = await _model.ServerAsync();

        (await ShownAsync(server, "set_range", OnTheThing("Spring", LowFlow, BelowThree))).TryGetProperty("mayStart", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("set_range", BelowThree)]
    [InlineData("delete_range", null)]
    public async Task A_range_declared_by_a_Thing_of_its_own_is_refused_and_that_Thing_is_named(string tool, string? condition)
    {
        var declaring = _model.DeclareRange(LowFlow, _model.SpringKind);
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        await using var server = await _model.ServerAsync();

        var refusal = await RefusedAsync(server, tool, OnTheThing("Spring", LowFlow, condition));

        refusal.Should().Contain(declaring.ToString()).And.Contain("set_input");
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_condition_the_platform_cannot_read_is_refused_with_its_reason_and_tried_on_no_Thing()
    {
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "set_range", OnTheThing("Spring", LowFlow, AConditionThePlatformCannotRead)))
            .Should().Contain("A value is missing after");

        _model.Judged.Should().BeEmpty();
    }

    [Fact]
    public async Task The_condition_a_range_has_already_is_refused()
    {
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "set_range", OnTheThing("Spring", LowFlow, BelowTwo))).Should().Contain("nothing to change");
    }

    [Fact]
    public async Task Bounds_the_earlier_range_held_are_shown_as_going()
    {
        _model.HoldRange(_model.Spring, LowFlow, BelowTwo, bounds: "0 to 2");
        await using var server = await _model.ServerAsync();

        Names(await ShownAsync(server, "set_range", OnTheThing("Spring 1", LowFlow, BelowThree)), "boundsThatGo").Should().Equal("flow: 0 to 2");
    }

    [Theory]
    [InlineData("set_range", "POST")]
    [InlineData("delete_range", "DELETE")]
    public async Task A_range_on_a_relationship_is_changed_and_the_answer_says_it_was_not_tried(string tool, string method)
    {
        _model.HoldRange(_model.SpringFeedsReservoir, "Shared", "share < 1");
        await using var server = await _model.ServerAsync();
        (string, object?)[] asked = [("range", "Shared"), ("relationship", _model.SpringFeedsReservoir.ToString())];
        if (tool == "set_range") asked = [.. asked, ("condition", "share < 0.5")];

        var change = Parsed(await AgreedAsync(server, tool, asked)).GetProperty("change");

        change.GetProperty("from").GetString().Should().Be("share < 1");
        change.GetProperty("relationship").GetProperty("predicate").GetString().Should().Be("feeds");
        change.GetProperty("notTried").GetString().Should().Contain("cannot be tried");
        change.TryGetProperty("tried", out _).Should().BeFalse();
        _model.Judged.Should().BeEmpty();
        var sent = _model.Writes.Should().ContainSingle().Subject;
        sent.Method.Should().Be(method);
        sent.Path.Should().Be($"/api/relationships/{_model.SpringFeedsReservoir}/ranges{(method == "DELETE" ? "/Shared" : "")}");
    }

    [Fact]
    public async Task A_range_removed_from_a_Thing_shows_the_condition_that_applies_again_and_answers_the_one_removed()
    {
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        _model.HoldRange(_model.Spring, LowFlow, BelowThree);
        _model.Meets(_model.Spring, BelowThree);
        await using var server = await _model.ServerAsync();

        var change = Parsed(await AgreedAsync(server, "delete_range", OnTheThing("Spring 1", LowFlow))).GetProperty("change");

        change.GetProperty("from").GetString().Should().Be(BelowThree);
        change.GetProperty("to").GetString().Should().Be(BelowTwo);
        change.GetProperty("inheritedFrom").GetString().Should().Be("Spring");
        Names(change, "wouldLeave").Should().Equal("Spring 1");
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("DELETE", $"/api/things/{_model.Spring}/ranges/Low%20flow"));
    }

    [Theory]
    [InlineData(LowFlow, "inherited from the kind")]
    [InlineData("Warm", "There is no range named")]
    public async Task A_range_the_Thing_does_not_itself_have_cannot_be_removed_from_it(string range, string why)
    {
        _model.HoldRange(_model.SpringKind, LowFlow, BelowTwo);
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "delete_range", OnTheThing("Spring 1", range))).Should().Contain(why);
    }

    [Theory]
    [InlineData("set_range")]
    [InlineData("delete_range")]
    public async Task A_personal_detail_and_the_platforms_records_are_refused(string tool)
    {
        var record = _model.Relate(_model.Spring, _model.StateRecord, _model.Hillside);
        await using var server = await _model.ServerAsync();
        (string, object?)[] Asked(string on, Guid which)
        {
            (string, object?)[] asked = [("range", LowFlow), (on, which.ToString())];
            return tool == "set_range" ? [.. asked, ("condition", BelowTwo)] : asked;
        }

        (await RefusedAsync(server, tool, Asked("thing", _model.Contact))).Should().Contain("personal detail");
        (await RefusedAsync(server, tool, Asked("relationship", _model.ContactOfTheSpring))).Should().Contain("personal detail");
        (await RefusedAsync(server, tool, Asked("relationship", record))).Should().Contain("The platform alone");
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_range_is_stated_on_either_a_Thing_or_a_relationship()
    {
        await using var server = await _model.ServerAsync();

        (await RefusedAsync(server, "set_range", ("range", LowFlow), ("condition", BelowTwo))).Should().Contain("either thing or relationship");
    }
}
