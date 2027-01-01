using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Moq;
using vos.Tests.Shared;
using Xunit;

namespace vos.Taproot.Tests;

public class ThePastIsAskedForWithOptionsTests
{
    private const string FirstOfMarch = "2026-03-01T00:00:00Z";

    private static readonly DateTime FirstOfMarchRead = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly StringWriter _writer = new();
    private readonly Mock<MyceliumClient> _mycelium = new("http://localhost:5000");
    private readonly Guid _reservoir = Guid.NewGuid();
    private readonly Guid _is = Guid.NewGuid();

    private async Task<string> RunAsync(string command)
    {
        await CommandHandler.RunAsync(new TemporalCommandHandler(command, _writer, _mycelium.Object).ExecuteAsync, _writer);
        return _writer.ToString();
    }

    private static JsonElement Read(string json) => JsonDocument.Parse(json).RootElement;

    private void Named(string name, Guid id) =>
        _mycelium.Setup(client => client.GetThingByNameAsync(name))
            .ReturnsAsync(new ThingByName(Read($$"""{"Id":"{{id}}","Name":"{{name}}"}"""), []));

    private JsonNode QuestionSentWith(string call) =>
        (JsonNode)_mycelium.Invocations.Single(invocation => invocation.Method.Name == call).Arguments[0];

    private JsonNode ChangesAsked() => QuestionSentWith(nameof(MyceliumClient.ListChangesAsync));

    private static IEnumerable<string> Texts(JsonNode asked, string list) =>
        asked[list]!.AsArray().Select(entry => entry!.GetValue<string>());

    [Fact]
    public async Task A_history_with_a_limit_asks_the_platform_for_the_newest_values()
    {
        _mycelium.Setup(client => client.GetPropertyHistoryAsync(_reservoir, "quantity", FirstOfMarchRead, null, 5))
            .ReturnsAsync(Read("""{"name":"North reservoir","samples":[],"more":true}"""));

        var printed = await RunAsync($"history {_reservoir} quantity {FirstOfMarch} --limit=5");

        printed.Should().Contain("\"more\": true");
    }

    [Fact]
    public async Task A_history_by_month_asks_for_one_figure_for_each_month_up_to_now()
    {
        _mycelium.Setup(client => client.GetPlatformTimeAsync()).ReturnsAsync(Read("""{"Now":"2026-03-02T00:00:00Z"}"""));
        _mycelium.Setup(client => client.ReduceHistoryAsync(It.IsAny<JsonNode>()))
            .ReturnsAsync(Read("""{"Groups":[{"Key":"2026-03","Value":12.5}]}"""));

        var printed = await RunAsync($"history {_reservoir} quantity {FirstOfMarch} --by=month --function=average");

        printed.Should().Contain("2026-03").And.Contain("12.5");
        var asked = QuestionSentWith(nameof(MyceliumClient.ReduceHistoryAsync));
        asked["ThingId"]!.GetValue<string>().Should().Be(_reservoir.ToString());
        asked["Property"]!.GetValue<string>().Should().Be("quantity");
        asked["WindowSeconds"]!.GetValue<int>().Should().Be(86_400);
        asked["Steps"]!.ToJsonString().Should().Be("""[{"Fold":"Month","Function":"Average"}]""");
    }

    [Theory]
    [InlineData("--by=month", "--function")]
    [InlineData("--function=Average", "--by")]
    [InlineData("--by=week --function=Average", "hour, day, month or year")]
    [InlineData("--by=month --function=Median", "Average, Min, Max, Sum or Count")]
    [InlineData("--by=month --function=Average --limit=5", "--limit")]
    [InlineData("2026-04-01T00:00:00Z --by=month --function=Average", "up to now")]
    [InlineData("--limit=five", "a whole number above 0")]
    [InlineData("--limit=0", "a whole number above 0")]
    public async Task Options_of_a_history_that_cannot_be_followed_are_refused_and_nothing_is_asked(string options, string said)
    {
        var printed = await RunAsync($"history {_reservoir} quantity {FirstOfMarch} {options}");

        printed.Should().StartWith("Error:").And.Contain(said);
        _mycelium.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_history_by_period_without_a_start_is_refused()
    {
        (await RunAsync($"history {_reservoir} quantity --by=month --function=Average")).Should().StartWith("Error:").And.Contain("start");

        _mycelium.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_deleted_Thing_is_asked_for_as_deleted()
    {
        _mycelium.Setup(client => client.GetThingAtTimeEvenIfDeletedSinceAsync(_reservoir, FirstOfMarchRead))
            .ReturnsAsync(Read("""{"Name":"Mill pond"}"""));

        (await RunAsync($"at {_reservoir} {FirstOfMarch} --deleted")).Should().Contain("Mill pond");
    }

    [Theory]
    [InlineData("--deleted")]
    [InlineData("--inherited")]
    public async Task An_option_of_a_past_read_is_refused_beside_now(string option)
    {
        (await RunAsync($"at {_reservoir} now {option}")).Should().StartWith("Error:").And.Contain("past instant");

        _mycelium.Invocations.Should().BeEmpty();
    }

    private static string Then(Guid id, string name, string properties, string outgoing = "") =>
        $$"""
        {"Id":"{{id}}","Name":"{{name}}","Properties":{{properties}},"InheritedOverrides":{},
         "OutgoingRelationships":[{{outgoing}}],"IncomingRelationships":[]}
        """;

    private string IsA(Guid kind) =>
        $$"""{"Id":"{{Guid.NewGuid()}}","SubjectId":"{{_reservoir}}","PredicateId":"{{_is}}","TargetId":"{{kind}}"}""";

    [Fact]
    public async Task Inherited_values_are_printed_beside_what_the_Thing_held_itself()
    {
        var kind = Guid.NewGuid();
        Named("is", _is);
        _mycelium.Setup(client => client.GetThingAtTimeAsync(_reservoir, FirstOfMarchRead))
            .ReturnsAsync(Read(Then(_reservoir, "North reservoir", """{"quantity":1200}""", IsA(kind))));
        _mycelium.Setup(client => client.GetThingAtTimeAsync(kind, FirstOfMarchRead))
            .ReturnsAsync(Read(Then(kind, "Reservoir", """{"capacityM3":5000,"fillPercent":24}""")));
        _mycelium.Setup(client => client.GetPropertiesAsync(_reservoir))
            .ReturnsAsync(Read("""{"fillPercent":{"Value":99,"Type":"vos.DerivedDecimal"}}"""));

        var printed = Read(await RunAsync($"at {_reservoir} {FirstOfMarch} --inherited"));

        printed.GetProperty("Properties").GetProperty("quantity").GetInt32().Should().Be(1200);
        var inherited = printed.GetProperty("InheritedValues").EnumerateArray().Should().ContainSingle().Subject;
        inherited.GetProperty("Name").GetString().Should().Be("capacityM3");
        inherited.GetProperty("Value").GetInt32().Should().Be(5000);
        inherited.GetProperty("InheritedFromName").GetString().Should().Be("Reservoir");
        printed.GetProperty("KeepsNoPastValue").EnumerateArray().Select(name => name.GetString()).Should().Equal("fillPercent");
        printed.GetProperty("AKindCouldNotBeRead").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task A_kind_that_cannot_be_read_at_the_instant_is_said_to_be_missing()
    {
        Named("is", _is);
        _mycelium.Setup(client => client.GetThingAtTimeAsync(_reservoir, FirstOfMarchRead))
            .ReturnsAsync(Read(Then(_reservoir, "North reservoir", "{}", IsA(Guid.NewGuid()))));
        _mycelium.Setup(client => client.GetPropertiesAsync(_reservoir)).ReturnsAsync(Read("{}"));

        var printed = Read(await RunAsync($"at {_reservoir} {FirstOfMarch} --inherited"));

        printed.GetProperty("AKindCouldNotBeRead").GetBoolean().Should().BeTrue();
    }

    private void TheChangesAre(string answer = """{"More":false,"Changes":[]}""") =>
        _mycelium.Setup(client => client.ListChangesAsync(It.IsAny<JsonNode>())).ReturnsAsync(Read(answer));

    [Fact]
    public async Task Changes_are_asked_for_the_Things_properties_and_predicates_named()
    {
        var feeds = Guid.NewGuid();
        var pond = Guid.NewGuid();
        Named("feeds", feeds);
        TheChangesAre("""{"More":true,"Changes":[]}""");

        var printed = await RunAsync(
            $"changes {FirstOfMarch} --things={_reservoir},{pond} --properties=quantity,level --predicates=feeds --limit=20");

        printed.Should().Contain("\"More\": true");
        var asked = ChangesAsked();
        Texts(asked, "Things").Should().Equal(_reservoir.ToString(), pond.ToString());
        Texts(asked, "Properties").Should().Equal("quantity", "level");
        Texts(asked, "Predicates").Should().Equal(feeds.ToString());
        asked["Since"]!.GetValue<string>().Should().Be("2026-03-01T00:00:00.0000000Z");
        asked["Limit"]!.GetValue<int>().Should().Be(20);
    }

    [Fact]
    public async Task A_start_without_a_time_zone_is_read_in_universal_time()
    {
        TheChangesAre();

        await RunAsync($"changes 2026-03-01 --things={_reservoir} --properties=quantity");

        ChangesAsked()["Since"]!.GetValue<string>().Should().Be("2026-03-01T00:00:00.0000000Z");
    }

    [Fact]
    public async Task Changes_of_a_kind_are_asked_for_its_Things_and_every_property_its_kinds_declare()
    {
        var catchment = Guid.NewGuid();
        TheChangesAre();
        _mycelium.Setup(client => client.GetThingsAsync(new ThingListNarrowing("Reservoir", catchment, 1001, null, null, null, null, null)))
            .ReturnsAsync(Read($$"""[{"Id":"{{_reservoir}}","Name":"North reservoir"}]"""));
        _mycelium.Setup(client => client.ReadSelectionAsync(It.IsAny<JsonNode>()))
            .ReturnsAsync(Read("""{"snapshot":{"things":[{"Name":"Reservoir","Properties":{"capacity":{},"quantity":{}}}]}}"""));

        await RunAsync($"changes {FirstOfMarch} --kind=Reservoir --within={catchment}");

        Texts(ChangesAsked(), "Things").Should().Equal(_reservoir.ToString());
        Texts(ChangesAsked(), "Properties").Should().Equal("capacity", "quantity");
        ChangesAsked().AsObject().ContainsKey("Limit").Should().BeFalse();
    }

    [Fact]
    public async Task A_kind_with_more_Things_than_one_request_takes_is_refused()
    {
        var many = string.Join(",", Enumerable.Range(0, 1001).Select(_ => $$"""{"Id":"{{Guid.NewGuid()}}"}"""));
        _mycelium.Setup(client => client.GetThingsAsync(It.IsAny<ThingListNarrowing>())).ReturnsAsync(Read($"[{many}]"));

        var printed = await TestCulture.InAsync(TestCulture.CommaDecimal, () => RunAsync($"changes {FirstOfMarch} --kind=Reservoir"));

        printed.Should().StartWith("Error:").And.Contain("1,000").And.Contain("--within");
        _mycelium.Verify(client => client.ListChangesAsync(It.IsAny<JsonNode>()), Times.Never);
    }

    private void TheSelectionHolds(string things) =>
        _mycelium.Setup(client => client.ReadSelectionAsync(It.IsAny<JsonNode>()))
            .ReturnsAsync(Read($$$"""{"snapshot":{"things":[{{{things}}}]}}"""));

    [Fact]
    public async Task Changes_of_named_Things_are_asked_for_every_property_they_and_their_kinds_declare()
    {
        TheChangesAre();
        TheSelectionHolds("""{"Name":"North reservoir","Properties":{"quantity":{}}},{"Name":"Reservoir","Properties":{"capacity":{}}}""");

        await RunAsync($"changes {FirstOfMarch} --things={_reservoir}");

        var selection = QuestionSentWith(nameof(MyceliumClient.ReadSelectionAsync));
        Texts(selection, "ids").Should().Equal(_reservoir.ToString());
        selection["includeIsAncestors"]!.GetValue<bool>().Should().BeTrue();
        Texts(ChangesAsked(), "Properties").Should().BeEquivalentTo("capacity", "quantity");
    }

    [Fact]
    public async Task Changes_of_Things_whose_kinds_declare_no_property_are_refused()
    {
        TheSelectionHolds("""{"Name":"North reservoir","Properties":{}}""");

        (await RunAsync($"changes {FirstOfMarch} --things={_reservoir}"))
            .Should().StartWith("Error:").And.Contain("declare no property");

        _mycelium.Verify(client => client.ListChangesAsync(It.IsAny<JsonNode>()), Times.Never);
    }

    [Fact]
    public async Task More_named_Things_than_one_request_takes_are_refused_and_nothing_is_asked()
    {
        var many = string.Join(",", Enumerable.Range(0, 1001).Select(_ => Guid.NewGuid()));

        (await RunAsync($"changes {FirstOfMarch} --things={many}")).Should().StartWith("Error:").And.Contain("Name fewer");

        _mycelium.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_kind_that_has_no_Things_is_refused()
    {
        _mycelium.Setup(client => client.GetThingsAsync(It.IsAny<ThingListNarrowing>())).ReturnsAsync(Read("[]"));

        (await RunAsync($"changes {FirstOfMarch} --kind=Reservoir"))
            .Should().StartWith("Error:").And.Contain("No Thing of kind 'Reservoir' was found");

        _mycelium.Verify(client => client.ListChangesAsync(It.IsAny<JsonNode>()), Times.Never);
    }

    [Fact]
    public async Task A_past_read_without_an_instant_is_refused_with_its_usage()
    {
        (await RunAsync($"at {_reservoir}")).Should().StartWith("Error:").And.Contain("Usage: temporal at");

        _mycelium.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_predicate_no_Thing_is_named_by_is_refused()
    {
        _mycelium.Setup(client => client.GetThingByNameAsync("feds")).ReturnsAsync(new ThingByName(null, []));

        (await RunAsync($"changes {FirstOfMarch} --things={_reservoir} --predicates=feds"))
            .Should().StartWith("Error:").And.Contain("No predicate is named 'feds'");
    }

    [Theory]
    [InlineData("changes", "Usage:")]
    [InlineData("changes yesterday --kind=Reservoir", "Invalid timestamp: yesterday")]
    [InlineData("changes 03/04/2026 --kind=Reservoir", "2026-01-15 or 2026-01-15T12:30:00Z")]
    [InlineData("changes 2026-03-01", "--things")]
    [InlineData("changes 2026-03-01 --kind=Reservoir --things=Pond", "--things")]
    [InlineData("changes 2026-03-01 --things=Pond --within=Hillside", "--kind")]
    [InlineData("changes 2026-03-01 --kind=Reservoir --limit=many", "--limit")]
    public async Task Changes_that_cannot_be_asked_for_are_refused_and_nothing_is_asked(string command, string said)
    {
        (await RunAsync(command)).Should().StartWith("Error:").And.Contain(said);

        _mycelium.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task The_usage_states_each_option()
    {
        (await RunAsync("")).Should().ContainAll(
            "--limit=N", "--by=", "--function=", "--inherited", "--deleted", "temporal changes <since>", "--things=", "--kind=", "--within=",
            "--properties=", "--predicates=");
    }
}
