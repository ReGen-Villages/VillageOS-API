using System.Net;
using System.Text.Json;
using FluentAssertions;
using Xunit;
using static vos.Hypha.Tests.AModelTakingChanges;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class ThingsAreAddedRenamedAndRemovedTests
{
    private readonly AModelTakingChanges _model = new();

    private (string, object?)[] ASecondSpring() =>
    [
        ("name", "Spring 2"), ("kind", "Spring"),
        ("values", new Dictionary<string, object> { ["flow"] = 12, ["keeper"] = "the parish", ["covered"] = true }),
        ("relationships", new object[]
        {
            new { predicate = "feeds", thing = "North reservoir" },
            new { predicate = "contains", thing = "Hillside", direction = "incoming" },
        }),
    ];

    [Fact]
    public async Task A_Thing_to_be_added_is_shown_with_its_kind_values_and_relationships_and_nothing_is_written()
    {
        await using var server = await _model.ServerAsync();

        var shown = await PreviewAsync(server, "create_thing", ASecondSpring());

        shown.GetProperty("written").GetBoolean().Should().BeFalse();
        var change = shown.GetProperty("change");
        change.GetProperty("name").GetString().Should().Be("Spring 2");
        change.GetProperty("kind").GetProperty("name").GetString().Should().Be("Spring");
        change.GetProperty("values").GetProperty("flow").GetProperty("value").GetDouble().Should().Be(12);
        change.GetProperty("relationships").EnumerateArray().Select(each => (
                each.GetProperty("predicate").GetString(), each.GetProperty("direction").GetString(), each.GetProperty("thing").GetProperty("name").GetString()))
            .Should().Equal(("feeds", "outgoing", "North reservoir"), ("contains", "incoming", "Hillside"));
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_Thing_agreed_to_is_added_with_its_kind_values_and_relationships_in_one_write_and_the_reason_is_reported()
    {
        _model.Hold(_model.SpringKind, "flow", "0", "vos.Decimal");
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(server, "create_thing", ASecondSpring()));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        var added = answer.GetProperty("thing").GetProperty("id").GetString();
        var sent = _model.Writes.Should().ContainSingle().Subject;
        sent.Path.Should().Be("/api/model/fragment");
        var thing = sent.Body!["Things"]!.AsArray().Should().ContainSingle().Subject!;
        thing["Id"]!.GetValue<string>().Should().Be(added);
        thing["Name"]!.GetValue<string>().Should().Be("Spring 2");
        thing["Properties"]!["flow"]!["typeInfo"]!.GetValue<string>().Should().Be("vos.Decimal", "the kind declares the type");
        thing["Properties"]!["keeper"]!["typeInfo"]!.GetValue<string>().Should().Be("vos.String");
        thing["Properties"]!["covered"]!["typeInfo"]!.GetValue<string>().Should().Be("vos.Boolean");
        sent.Body["Relationships"]!.AsArray()
            .Select(each => (each!["Subject"]!.GetValue<string>(), each["Target"]!.GetValue<string>()))
            .Should().BeEquivalentTo(
            [
                (added, _model.SpringKind.ToString()), (added, _model.Reservoir.ToString()), (_model.Hillside.ToString(), added),
            ]);
        _model.Reported.Should().ContainSingle().Which["description"]!.GetValue<string>().Should().Contain(WhyItChanges);
    }

    [Fact]
    public async Task A_Thing_the_platform_refuses_is_answered_as_not_written_and_nothing_else_is_sent()
    {
        _model.Refusing = _ => Json("""{"error":"The relationship is not allowed here."}""", HttpStatusCode.BadRequest);
        await using var server = await _model.ServerAsync();

        var refused = await AgreedAsync(server, "create_thing", ASecondSpring());

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("nothing was written").And.Contain("not allowed here");
        _model.Writes.Should().ContainSingle();
    }

    [Fact]
    public async Task A_Thing_whose_name_another_of_the_kind_has_is_shown_with_the_one_that_has_it()
    {
        await using var server = await _model.ServerAsync();

        var shown = await PreviewAsync(server, "create_thing", ("name", "Spring 1"), ("kind", "Spring"));
        var unique = await PreviewAsync(server, "create_thing", ("name", "Spring"), ("kind", "Spring"));

        shown.GetProperty("change").GetProperty("alreadyNamedSo").EnumerateArray().Select(id => id.GetString())
            .Should().Equal(_model.Spring.ToString());
        unique.GetProperty("change").TryGetProperty("alreadyNamedSo", out _).Should().BeFalse("only a whole name counts");
    }

    [Fact]
    public async Task A_Thing_added_once_is_not_added_again_by_the_same_agreed_call()
    {
        (string, object?)[] asked = [("name", "Spring 2"), ("kind", "Spring")];
        await using var server = await _model.ServerAsync();
        var digest = (await PreviewAsync(server, "create_thing", asked)).GetProperty("digest").GetString();
        _model.Thing("Spring 2", _model.SpringKind);

        var answer = Parsed(await AskingATool.AskAsync(
            server, "create_thing", With(asked, ("preview", false), ("confirm_digest", digest))));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        answer.GetProperty("digest").GetString().Should().NotBe(digest);
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_Thing_whose_relationship_calls_a_service_is_shown_with_the_service()
    {
        await using var server = await _model.ServerAsync();

        var shown = await PreviewAsync(
            server, "create_thing", ("name", "Gauge 2"), ("kind", "Spring"),
            ("relationships", new object[] { new { predicate = "reads", thing = "North reservoir" } }));

        shown.GetProperty("change").GetProperty("relationships")[0].GetProperty("calls").GetProperty("service").GetString()
            .Should().Be("Gauge service");
    }

    [Theory]
    [InlineData("values", """{"flow":[1,2]}""", "flow")]
    [InlineData("relationships", """[{"predicate":"feeds","thing":"North reservoir","direction":"both"}]""", "both")]
    public async Task A_value_or_a_direction_that_cannot_be_written_is_refused_in_words(string argument, string given, string named)
    {
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(
            server, "create_thing",
            With([("name", "Spring 2"), ("kind", "Spring"), (argument, JsonSerializer.Deserialize<JsonElement>(given))]));

        refusal.Should().Contain(named);
    }

    [Fact]
    public async Task A_value_for_a_property_the_platform_works_out_is_refused_and_nothing_is_written()
    {
        _model.Hold(_model.SpringKind, "flow", "0", "vos.DerivedDecimal");
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(server, "create_thing", With(ASecondSpring()));

        refusal.Should().Contain("flow").And.Contain("derived property");
        _model.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("create_thing")]
    [InlineData("rename_thing")]
    public async Task A_name_of_spaces_alone_is_refused(string tool)
    {
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(
            server, tool, With([("name", "  "), tool == "create_thing" ? ("kind", "Spring") : ("thing", "Spring 1")]));

        refusal.Should().Contain("name");
    }

    [Fact]
    public async Task A_kind_to_be_renamed_is_shown_with_who_asks_for_the_old_name()
    {
        _model.Declarations = """
            {"ReaderCategoriesSearched":["conditions"],"Properties":[{"Name":"Spring","Archetypes":[],"OwnerCount":1,"ReadBy":[]}],
             "Predicates":[{"Name":"feeds","RelationshipCount":1,"ReadBy":["a page"]}],
             "Archetypes":[{"Name":"Spring","MemberCount":1,"ReadBy":["the condition of LowFlow"]}]}
            """;
        await using var server = await _model.ServerAsync();

        var change = (await PreviewAsync(server, "rename_thing", ("thing", "Spring"), ("name", "Source"))).GetProperty("change");

        change.GetProperty("from").GetString().Should().Be("Spring");
        change.GetProperty("to").GetString().Should().Be("Source");
        change.GetProperty("askedForByTheOldName").EnumerateArray()
            .Select(each => (each.GetProperty("as").GetString(), each.GetProperty("readBy").EnumerateArray().Select(reader => reader.GetString()).SingleOrDefault()))
            .Should().BeEquivalentTo([("a kind", "the condition of LowFlow"), ("a property", (string?)null)]);
    }

    [Fact]
    public async Task A_Thing_agreed_to_be_renamed_keeps_its_identifier_and_the_answer_gives_the_earlier_name()
    {
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(server, "rename_thing", ("thing", "Spring 1"), ("name", "Upper spring")));

        answer.GetProperty("change").GetProperty("from").GetString().Should().Be("Spring 1");
        answer.GetProperty("change").TryGetProperty("askedForByTheOldName", out _).Should().BeFalse();
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("PUT", $"/api/things/{_model.Spring}/name"));
        sent.Body!["Name"]!.GetValue<string>().Should().Be("Upper spring");
    }

    [Fact]
    public async Task A_Thing_removed_before_the_write_arrives_is_not_answered_as_renamed()
    {
        _model.Refusing = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        await using var server = await _model.ServerAsync();

        var refused = await AgreedAsync(server, "rename_thing", ("thing", "Spring 1"), ("name", "Upper spring"));

        refused.IsError.Should().BeTrue();
        TextOf(refused).Should().Contain("nothing was written");
        _model.Reported.Should().ContainSingle().Which["succeeded"]!.GetValue<bool>().Should().BeFalse();
    }

    [Theory]
    [InlineData("""12""", "vos.Double")]
    [InlineData("""12.5""", "vos.Double")]
    [InlineData("\"the parish\"", "vos.String")]
    [InlineData("""true""", "vos.Boolean")]
    public async Task A_property_agreed_to_is_added_with_the_type_of_its_value(string value, string type)
    {
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(
            server, "add_property", ("thing", "Spring 1"), ("property", "supplier"), ("value", JsonSerializer.Deserialize<JsonElement>(value))));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("POST", $"/api/things/{_model.Spring}/properties"));
        sent.Body!["Name"]!.GetValue<string>().Should().Be("supplier");
        sent.Body["Type"]!.GetValue<string>().Should().Be(type);
        sent.Body["Value"]!.ToJsonString().Should().Be(value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_property_the_Thing_has_already_is_not_added_and_the_tool_that_sets_it_is_named(bool inherited)
    {
        _model.Hold(_model.Spring, "flow", "4.5", "vos.Double", inherited);
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(
            server, "add_property", With([("thing", "Spring 1"), ("property", "flow"), ("value", 12)]));

        refusal.Should().Contain("flow").And.Contain("set_input");
    }

    [Fact]
    public async Task A_property_whose_name_would_lead_to_another_route_is_refused_in_words_and_nothing_is_written()
    {
        await using var server = await _model.ServerAsync();

        var refusal = await AskingATool.RefusalAsync(
            server, "add_property", With([("thing", "Spring 1"), ("property", "../flow"), ("value", 12)]));

        refusal.Should().Contain("../flow").And.Contain("is not a path to one of the platform's routes");
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_Thing_to_be_removed_is_shown_with_the_relationships_that_go_and_that_it_cannot_be_undone()
    {
        await using var server = await _model.ServerAsync();

        var change = (await PreviewAsync(server, "delete_thing", ("thing", "Spring 1"))).GetProperty("change");

        change.GetProperty("thing").GetProperty("name").GetString().Should().Be("Spring 1");
        change.GetProperty("cannotBeUndone").GetBoolean().Should().BeTrue();
        change.GetProperty("stays").GetString().Should().Contain("contains");
        change.TryGetProperty("thingsOfTheKind", out _).Should().BeFalse();
        change.GetProperty("relationshipsThatGo").EnumerateArray().Select(each => (
                each.GetProperty("predicate").GetString(), each.GetProperty("direction").GetString(), each.GetProperty("count").GetInt32(),
                each.GetProperty("things")[0].GetString()))
            .Should().BeEquivalentTo(
            [
                ("is", "outgoing", 1, "Spring"), ("contains", "incoming", 1, "Hillside"), ("feeds", "outgoing", 1, "North reservoir"),
                ("lookedAfterBy", "outgoing", 1, "a personal detail, withheld"),
            ]);
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_Thing_with_more_relationships_than_are_named_is_shown_with_all_of_them_counted()
    {
        foreach (var number in Enumerable.Range(2, 60)) _model.Relate(_model.Thing($"Spring {number}"), _model.Feeds, _model.Reservoir);
        await using var server = await _model.ServerAsync();

        var change = (await PreviewAsync(server, "delete_thing", ("thing", "North reservoir"))).GetProperty("change");

        var feeds = change.GetProperty("relationshipsThatGo").EnumerateArray().Single(each => each.GetProperty("predicate").GetString() == "feeds");
        feeds.GetProperty("count").GetInt32().Should().Be(61);
        change.GetProperty("relationshipsThatGo").EnumerateArray().Sum(each => each.GetProperty("things").GetArrayLength()).Should().Be(50);
    }

    [Fact]
    public async Task A_kind_to_be_removed_is_shown_with_how_many_Things_are_of_it()
    {
        _model.Thing("Spring 2", _model.SpringKind);
        await using var server = await _model.ServerAsync();

        var change = (await PreviewAsync(server, "delete_thing", ("thing", "Spring"))).GetProperty("change");

        change.GetProperty("thingsOfTheKind").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task A_Thing_agreed_to_be_removed_is_removed()
    {
        await using var server = await _model.ServerAsync();

        var answer = Parsed(await AgreedAsync(server, "delete_thing", ("thing", "Spring 1")));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        var sent = _model.Writes.Should().ContainSingle().Subject;
        (sent.Method, sent.Path).Should().Be(("DELETE", $"/api/things/{_model.Spring}"));
    }

    [Fact]
    public async Task A_Thing_whose_relationships_past_those_named_changed_since_it_was_shown_is_shown_again()
    {
        var spares = Enumerable.Range(2, 60).Select(number => _model.Thing($"Spring {number}")).ToList();
        foreach (var spare in spares) _model.Relate(spare, _model.Feeds, _model.Reservoir);
        await using var server = await _model.ServerAsync();
        var digest = (await PreviewAsync(server, "delete_thing", ("thing", "North reservoir"))).GetProperty("digest").GetString();
        _model.Relate(_model.Gauge, _model.Feeds, _model.Reservoir);

        var answer = Parsed(await AskingATool.AskAsync(
            server, "delete_thing", With([("thing", "North reservoir")], ("preview", false), ("confirm_digest", digest))));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        _model.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("rename_thing", "thing")]
    [InlineData("add_property", "thing")]
    [InlineData("delete_thing", "thing")]
    [InlineData("create_thing", "kind")]
    public async Task A_personal_detail_is_neither_changed_nor_named(string tool, string argument)
    {
        await using var server = await _model.ServerAsync();
        var withheld = tool == "create_thing" ? "Contact" : _model.Contact.ToString();

        var refusal = await AskingATool.RefusalAsync(server, tool, With(
        [
            (argument, withheld),
            .. tool is "rename_thing" or "create_thing" ? new (string, object?)[] { ("name", "Rowan") } : [],
            .. tool is "add_property" ? new (string, object?)[] { ("property", "phone"), ("value", "none") } : [],
        ]));

        refusal.Should().NotContain(ContactsAddress).And.NotContain("not available");
        _model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task Each_tool_says_whether_it_destroys_and_none_is_offered_to_a_viewer()
    {
        string[] tools = ["create_thing", "rename_thing", "add_property", "delete_thing"];
        await using var server = await _model.ServerAsync();
        await using var forAViewer = await _model.ServerAsync("viewer");

        var marked = (await server.Client.ListToolsAsync()).Where(tool => tools.Contains(tool.Name))
            .ToDictionary(tool => tool.Name, tool => tool.ProtocolTool.Annotations!.DestructiveHint);

        marked.Should().BeEquivalentTo(new Dictionary<string, bool?>
        {
            ["create_thing"] = false, ["rename_thing"] = false, ["add_property"] = false, ["delete_thing"] = true,
        });
        (await forAViewer.ListedToolNamesAsync()).Should().NotContain(tools);
    }
}
