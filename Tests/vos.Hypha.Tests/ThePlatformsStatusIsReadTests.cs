using System.Text.Json;
using FluentAssertions;
using Xunit;
using static vos.Hypha.Tests.AskingATool;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests;

public class ThePlatformsStatusIsReadTests
{
    private const string Fills = "5c1d9e3f-7a2b-4c60-9d18-2e3f4a5b6c71";
    private const string Drains = "5c1d9e3f-7a2b-4c60-9d18-2e3f4a5b6c72";
    private const string Gauges = "5c1d9e3f-7a2b-4c60-9d18-2e3f4a5b6c73";

    private static readonly string[] NeverAnswered =
        ["/srv/programs/fills.dll", "--secretArgument", "10.0.0.7", "7102", "48213", "hillside.seed.json", "fills-subdomain", "9157", "8246"];

    internal static Func<HttpRequestMessage, HttpResponseMessage> APlatform(string phase = "Done", string role = "viewer") =>
        MyceliumFor(() => role, request => request.RequestUri!.AbsolutePath switch
        {
            "/api/mycelium/startup-status" => Json(
                $$"""{"IsLoading":{{(phase is "Done" or "Failed" ? "false" : "true")}},"CurrentFile":"hillside.seed.json","Phase":"{{phase}}","ThingsLoaded":9157,"ThingsTotal":9157}"""),
            "/api/time" => Json("""{"Now":"2026-09-01T08:00:00+00:00","Rate":1,"Simulated":false}"""),
            "/api/mycelium/connections" => Json($$"""
                [{"ConnectionId":"{{Fills}}","Name":"Fills","Trigger":"graph","Subdomain":"fills-subdomain","State":null,"BindsService":true,
                  "ExecutablePath":"/srv/programs/fills.dll","EndpointUrl":"https://10.0.0.7","ServicePort":"7102","ServiceArguments":"--secretArgument"},
                 {"ConnectionId":"{{Drains}}","Name":"Drains","Trigger":"http","State":"Low flow","BindsService":true},
                 {"ConnectionId":"{{Gauges}}","Name":"Gauges","Trigger":null,"State":null,"BindsService":false}]
                """),
            "/api/mycelium/services" => Json($$"""
                [{"HandlerId":"{{Fills}}","ServiceName":"Fills","EndpointUrl":"https://10.0.0.7","HealthEndpoint":"https://10.0.0.7/health","HealthStatus":"Healthy",
                  "Stats":{"RequestsForwarded":4,"ErrorCount":1,"AverageResponseMilliseconds":12.5,"RefusedCallCount":8246},
                  "IsRunning":true,"ProcessId":48213,"LastContactTime":"2026-09-01T07:59:00Z","ConsecutiveFailures":0},
                 {"HandlerId":"{{Drains}}","ServiceName":"Drains","HealthStatus":"Unreachable",
                  "Stats":{"RequestsForwarded":0,"ErrorCount":0,"AverageResponseMilliseconds":0},
                  "IsRunning":false,"ProcessId":null,"LastContactTime":null,"ConsecutiveFailures":3}]
                """),
            "/api/engines/metrics" => Json("""
                {"Ranges":{"RegisteredRanges":70},"DerivedProperties":{"Definitions":12,"MaterializedEntries":340},
                 "Requests":{"Reads":{"Count":900,"Failures":2,"AverageMilliseconds":1.5},"Writes":{"Count":80,"Failures":0,"AverageMilliseconds":4}}}
                """),
            "/api/model/versions" => Json("""{"FullHistoryProperties":10,"VersionsHeld":450,"LongestChain":33}"""),
            "/api/snapshots/resolution/metrics" => Json("""{"Resolutions":61,"Retries":0,"LockedPasses":0}"""),
            _ => null!,
        });

    private static IEnumerable<string> AskedOf(ServerUnderTest server) =>
        server.Mycelium.Requests.Select(request => request.RequestUri!.AbsolutePath);

    [Fact]
    public async Task A_connection_that_needs_attention_comes_first_with_what_is_known_of_its_service()
    {
        await using var server = await StartAsync(APlatform());

        var status = await AnswerAsync(server, "platform_status");

        status.GetProperty("ready").GetBoolean().Should().BeTrue();
        status.GetProperty("phase").ValueKind.Should().Be(JsonValueKind.Null);
        status.GetProperty("modelTime").GetDateTime().ToUniversalTime().Hour.Should().Be(8);
        status.GetProperty("simulated").GetBoolean().Should().BeFalse();
        var connections = status.GetProperty("connections").EnumerateArray().ToList();
        connections.Select(each => each.GetProperty("name").GetString()).Should().Equal("Drains", "Fills", "Gauges");
        connections[0].GetProperty("health").GetString().Should().Be("Unreachable");
        connections[0].GetProperty("failuresInARow").GetInt32().Should().Be(3);
        connections[0].GetProperty("startedBy").GetString().Should().Be("http");
        connections[0].GetProperty("state").GetString().Should().Be("Low flow");
        connections[1].GetProperty("running").GetBoolean().Should().BeTrue();
        connections[1].GetProperty("requests").GetInt64().Should().Be(4);
        connections[1].GetProperty("errors").GetInt64().Should().Be(1);
        connections[1].GetProperty("averageMilliseconds").GetDouble().Should().Be(12.5);
        connections[2].GetProperty("hasService").GetBoolean().Should().BeFalse();
        connections[2].GetProperty("health").ValueKind.Should().Be(JsonValueKind.Null);
        status.GetProperty("moreExist").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Connections_past_the_limit_are_left_out_and_the_answer_says_more_exist()
    {
        await using var server = await StartAsync(APlatform());

        var status = await AnswerAsync(server, "platform_status", ("limit", 1));

        status.GetProperty("connections").EnumerateArray().Should().ContainSingle().Which.GetProperty("name").GetString().Should().Be("Drains");
        status.GetProperty("moreExist").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Figures_are_read_only_when_asked_for()
    {
        await using var server = await StartAsync(APlatform());

        var status = await AnswerAsync(server, "platform_status");

        status.GetProperty("figures").ValueKind.Should().Be(JsonValueKind.Null);
        AskedOf(server).Should().NotContain(["/api/engines/metrics", "/api/model/versions", "/api/snapshots/resolution/metrics"]);
    }

    [Fact]
    public async Task The_figures_say_which_of_them_cover_every_model()
    {
        await using var server = await StartAsync(APlatform());

        var status = await AnswerAsync(server, "platform_status", ("figures", true));

        var figures = status.GetProperty("figures");
        figures.GetProperty("reads").GetProperty("count").GetInt64().Should().Be(900);
        figures.GetProperty("reads").GetProperty("failures").GetInt64().Should().Be(2);
        figures.GetProperty("writes").GetProperty("averageMilliseconds").GetDouble().Should().Be(4);
        figures.GetProperty("ranges").GetInt64().Should().Be(70);
        figures.GetProperty("derivedValues").GetInt64().Should().Be(340);
        figures.GetProperty("pastValuesHeld").GetInt64().Should().Be(450);
        figures.GetProperty("longestPast").GetInt64().Should().Be(33);
        figures.GetProperty("selections").GetInt64().Should().Be(61);
        status.GetProperty("notes").EnumerateArray().Select(note => note.GetString()).Should().ContainSingle()
            .Which.Should().Contain("every model");
    }

    [Theory]
    [InlineData("Replaying")]
    [InlineData("Failed")]
    public async Task A_platform_that_has_not_started_up_is_not_called_ready_and_nothing_more_is_asked(string phase)
    {
        await using var server = await StartAsync(APlatform(phase));

        var status = await AnswerAsync(server, "platform_status", ("figures", true));

        status.GetProperty("ready").GetBoolean().Should().BeFalse();
        status.GetProperty("phase").GetString().Should().Be(phase);
        status.GetProperty("modelTime").ValueKind.Should().Be(JsonValueKind.Null);
        status.GetProperty("connections").EnumerateArray().Should().BeEmpty();
        AskedOf(server).Should().NotContain(["/api/time", "/api/mycelium/connections", "/api/mycelium/services", "/api/engines/metrics"]);
    }

    [Theory]
    [InlineData("viewer")]
    [InlineData("admin")]
    public async Task No_path_argument_address_port_process_or_file_name_is_answered(string role)
    {
        await using var server = await StartAsync(APlatform(role: role));

        var answer = await AskAsync(server, "platform_status", ("figures", true));

        answer.IsError.Should().NotBe(true, TextOf(answer));
        var whole = JsonSerializer.Serialize(answer);
        foreach (var text in NeverAnswered) whole.Should().NotContain(text);
    }
}
