using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using vos.Hypha.Registry;
using vos.PlatformClient;
using vos.Tests.Shared;
using Xunit;

namespace vos.Hypha.Tests;

public class EveryRouteIsStatedByAToolOrExcludedForAReasonTests
{
    private static readonly Dictionary<string, IReadOnlyList<string>> OneToolReadingAThing =
        new() { ["get_thing"] = ["GET /api/things/{id:guid}"] };

    [Fact]
    public void Each_of_the_servers_own_tools_states_the_routes_it_reaches()
    {
        var stated = RoutesStatedByTheServersTools();

        stated.Should().NotBeEmpty("the rule must be asked of the tools the server ships, or it passes over nothing");
        RouteCoverage.BrokenStatements(stated).Should().BeEmpty();
    }

    [Fact]
    public void The_shipped_exclusions_break_no_rule() =>
        RouteCoverage.BrokenExclusions(RouteCoverage.ShippedExclusions(), RoutesStatedByTheServersTools()).Should().BeEmpty();

    [Fact]
    public void A_tool_that_states_no_route_breaks_a_rule() =>
        RouteCoverage.BrokenStatements(new Dictionary<string, IReadOnlyList<string>> { ["get_thing"] = [] })
            .Should().ContainSingle().Which.Should().Contain("get_thing").And.Contain("states no route");

    [Theory]
    [InlineData("/api/things/{id:guid}")]
    [InlineData("GET api/things/{id:guid}")]
    [InlineData("FETCH /api/things/{id:guid}")]
    [InlineData("GET /things/{id:guid}")]
    public void A_statement_that_is_not_a_method_and_a_path_under_api_breaks_a_rule(string route) =>
        RouteCoverage.BrokenStatements(new Dictionary<string, IReadOnlyList<string>> { ["get_thing"] = [route] })
            .Should().ContainSingle().Which.Should().Contain(route);

    [Fact]
    public void A_tool_that_states_its_routes_breaks_no_rule() =>
        RouteCoverage.BrokenStatements(OneToolReadingAThing).Should().BeEmpty();

    [Fact]
    public void An_exclusion_of_a_kind_not_named_breaks_a_rule() =>
        BrokenBy(new RouteExclusion("GET /api/time", "Not needed")).Should().ContainSingle().Which.Should().Contain("Not needed");

    [Fact]
    public void An_exclusion_kept_for_M3_that_names_no_group_breaks_a_rule() =>
        BrokenBy(new RouteExclusion("GET /api/time", RouteCoverage.KeptForM3)).Should().ContainSingle()
            .Which.Should().Contain("GET /api/time").And.Contain("group");

    [Fact]
    public void An_exclusion_kept_for_M3_in_a_group_the_Story_does_not_name_breaks_a_rule() =>
        BrokenBy(new RouteExclusion("GET /api/time", RouteCoverage.KeptForM3, Group: "clocks")).Should().ContainSingle()
            .Which.Should().Contain("clocks");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void An_exclusion_of_the_kind_other_with_no_sentence_breaks_a_rule(string? reason) =>
        BrokenBy(new RouteExclusion("GET /api/time", RouteCoverage.Other, Reason: reason)).Should().ContainSingle()
            .Which.Should().Contain("GET /api/time").And.Contain("reason");

    [Fact]
    public void A_route_excluded_twice_breaks_a_rule() =>
        BrokenBy(
                new RouteExclusion("GET /api/time", RouteCoverage.KeptForM3, Group: "time"),
                new RouteExclusion("GET /api/time", "Called by a service"))
            .Should().ContainSingle().Which.Should().Contain("GET /api/time").And.Contain("twice");

    [Fact]
    public void A_route_a_tool_states_and_an_exclusion_names_breaks_a_rule() =>
        BrokenBy(new RouteExclusion("GET /api/things/{id:guid}", "Called by a browser page")).Should().ContainSingle()
            .Which.Should().Contain("GET /api/things/{id:guid}").And.Contain("get_thing");

    [Fact]
    public void Exclusions_of_each_named_kind_with_what_it_asks_break_no_rule() =>
        BrokenBy(
                new RouteExclusion("GET /api/time", RouteCoverage.KeptForM3, Group: "time"),
                new RouteExclusion("POST /api/auth/login", "Signing in and credentials"),
                new RouteExclusion("POST /api/mycelium/register", "Called by a service"),
                new RouteExclusion("GET /api/logs/stream", "Called by a browser page"),
                new RouteExclusion("POST /api/security/policy-reports", RouteCoverage.Other, Reason: "A browser posts it unasked."))
            .Should().BeEmpty();

    [Fact]
    public void A_route_no_tool_states_and_no_exclusion_names_is_named_as_missing() =>
        RouteCoverage.Missing(
                ["GET /api/things/{id:guid}", "GET /api/time", "POST /api/auth/login"],
                OneToolReadingAThing,
                [new RouteExclusion("POST /api/auth/login", "Signing in and credentials")])
            .Should().Equal("GET /api/time");

    [Fact]
    public void Every_route_stated_or_excluded_leaves_none_missing() =>
        RouteCoverage.Missing(
                ["GET /api/things/{id:guid}", "GET /api/time"],
                OneToolReadingAThing,
                [new RouteExclusion("GET /api/time", RouteCoverage.KeptForM3, Group: "time")])
            .Should().BeEmpty();

    [Fact]
    public void Each_mark_the_server_ships_names_a_work_item() =>
        RouteCoverage.BrokenMarks([.. ListedByTheServersTools(), .. RouteCoverage.Listed(RouteCoverage.ShippedExclusions())])
            .Should().BeEmpty();

    [Theory]
    [InlineData(0, null)]
    [InlineData(-5, null)]
    [InlineData(null, 0)]
    [InlineData(null, -5)]
    public void A_mark_that_names_no_work_item_breaks_a_rule(int? notOnMyceliumYet, int? leavingMycelium) =>
        RouteCoverage.BrokenMarks([new ListedRoute("get_weather", "GET /api/weather", notOnMyceliumYet, leavingMycelium)])
            .Should().ContainSingle().Which.Should().Contain("get_weather").And.Contain("GET /api/weather").And.Contain("work item");

    [Fact]
    public void A_route_marked_as_arriving_and_as_leaving_breaks_a_rule() =>
        RouteCoverage.BrokenMarks([new ListedRoute("get_weather", "GET /api/weather", 1234, 1235)])
            .Should().ContainSingle().Which.Should().Contain("get_weather").And.Contain("GET /api/weather").And.Contain("both");

    [Fact]
    public void A_route_with_one_mark_or_none_breaks_no_rule() =>
        RouteCoverage.BrokenMarks(
            [
                new ListedRoute("get_weather", "GET /api/weather", NotOnMyceliumYet: 1234),
                new ListedRoute("get_weather", "GET /api/forecast", LeavingMycelium: 1234),
                new ListedRoute("get_time", "GET /api/time"),
            ])
            .Should().BeEmpty();

    [Fact]
    public void A_listed_route_Mycelium_does_not_have_is_named_with_what_lists_it() =>
        RouteCoverage.NotOnMycelium(
                ["GET /api/time"],
                [new ListedRoute("get_time", "GET /api/time"), new ListedRoute("get_weather", "GET /api/weather")])
            .Should().ContainSingle().Which.Should().Contain("get_weather").And.Contain("GET /api/weather");

    [Fact]
    public void An_exclusion_of_a_route_Mycelium_does_not_have_is_named_with_the_file_that_holds_it() =>
        RouteCoverage.NotOnMycelium(["GET /api/time"], RouteCoverage.Listed([new RouteExclusion("GET /api/weather", "Called by a service")]))
            .Should().ContainSingle().Which.Should().Contain("RoutesNoToolReaches.json").And.Contain("GET /api/weather");

    [Fact]
    public void A_marked_route_Mycelium_does_not_have_is_not_named() =>
        RouteCoverage.NotOnMycelium(
                ["GET /api/time"],
                [
                    new ListedRoute("get_weather", "GET /api/weather", NotOnMyceliumYet: 1234),
                    new ListedRoute("get_weather", "GET /api/forecast", LeavingMycelium: 1234),
                ])
            .Should().BeEmpty();

    [Fact]
    public void A_mark_whose_route_has_arrived_is_to_be_removed() =>
        RouteCoverage.MarksToRemove(["GET /api/weather"], [new ListedRoute("get_weather", "GET /api/weather", NotOnMyceliumYet: 1234)])
            .Should().ContainSingle().Which.Should().Contain("get_weather").And.Contain("GET /api/weather").And.Contain("1234");

    [Fact]
    public void An_entry_whose_route_has_left_is_to_be_removed_with_its_mark() =>
        RouteCoverage.MarksToRemove([], [new ListedRoute("get_weather", "GET /api/weather", LeavingMycelium: 1234)])
            .Should().ContainSingle().Which.Should().Contain("get_weather").And.Contain("GET /api/weather").And.Contain("1234");

    [Fact]
    public void A_mark_still_waiting_for_its_route_and_an_entry_with_none_are_kept() =>
        RouteCoverage.MarksToRemove(
                ["GET /api/forecast", "GET /api/time"],
                [
                    new ListedRoute("get_weather", "GET /api/weather", NotOnMyceliumYet: 1234),
                    new ListedRoute("get_weather", "GET /api/forecast", LeavingMycelium: 1234),
                    new ListedRoute("get_time", "GET /api/time"),
                ])
            .Should().BeEmpty();

    [Fact]
    public void A_mark_written_in_the_list_of_exclusions_is_read() =>
        RouteCoverage.Listed(RouteCoverage.Read(
                """[{"route": "GET /api/weather", "kind": "Called by a service", "notOnMyceliumYet": 1234}, {"route": "GET /api/time", "kind": "Called by a service", "leavingMycelium": 1235}]"""))
            .Select(listed => (listed.Route, listed.NotOnMyceliumYet, listed.LeavingMycelium))
            .Should().Equal(("GET /api/weather", 1234, null), ("GET /api/time", null, 1235));

    [Fact]
    public void Routes_a_tool_states_together_are_read_with_their_marks_beside_those_it_states_alone() =>
        StatedBy(McpServerTool.Create(Weather))
            .Select(stated => (stated.Route, stated.NotOnMyceliumYet, stated.LeavingMycelium))
            .Should().BeEquivalentTo(new[] { ("GET /api/weather", 1234, 0), ("GET /api/forecast", 0, 1235), ("GET /api/time", 0, 0) });

    private static IEnumerable<string> BrokenBy(params RouteExclusion[] exclusions) =>
        RouteCoverage.BrokenExclusions(exclusions, OneToolReadingAThing);

    internal static IEnumerable<string> CallsNotStated(string tool, IEnumerable<(string Method, string Path)> called)
    {
        var stated = RoutesStatedByTheServersTools()[tool];
        return called
            .Where(call => call.Path != TokenRoute.Path)
            .Where(call => !stated.Any(route => RouteCoverage.IsReachedBy(route, call)))
            .Select(call => $"{tool} called {call.Method} {call.Path}");
    }

    private static Dictionary<string, IReadOnlyList<string>> RoutesStatedByTheServersTools() =>
        StatedByTheServersTools().ToDictionary(
            tool => tool.Key, tool => (IReadOnlyList<string>)tool.Value.Select(stated => stated.Route).ToList());

    private static IEnumerable<ListedRoute> ListedByTheServersTools() =>
        StatedByTheServersTools().SelectMany(tool => tool.Value.Select(stated => new ListedRoute(
            tool.Key,
            stated.Route,
            stated.NotOnMyceliumYet == 0 ? null : stated.NotOnMyceliumYet,
            stated.LeavingMycelium == 0 ? null : stated.LeavingMycelium)));

    private static Dictionary<string, List<ReachesRouteAttribute>> StatedByTheServersTools()
    {
        using var services = new ServiceCollection()
            .AddPlatformServer(new MyceliumClient(ServerUnderTest.MyceliumUrl, ServerUnderTest.ApiKey))
            .Services.BuildServiceProvider();
        return services.GetServices<McpServerTool>()
            .Where(tool => !tool.Metadata.OfType<AsksTheIntakeServiceAttribute>().Any())
            .ToDictionary(tool => tool.ProtocolTool.Name, StatedBy);
    }

    private static List<ReachesRouteAttribute> StatedBy(McpServerTool tool) =>
        [.. tool.Metadata.OfType<StatesRoutesAttribute>().SelectMany(statement => statement.Routes)];

    private sealed class ReachesTheWeatherRoutesAttribute : StatesRoutesAttribute
    {
        public override IReadOnlyList<ReachesRouteAttribute> Routes =>
            [new("GET /api/weather") { NotOnMyceliumYet = 1234 }, new("GET /api/forecast") { LeavingMycelium = 1235 }];
    }

    [ReachesTheWeatherRoutes]
    [ReachesRoute("GET /api/time")]
    private static string Weather() => "";
}
