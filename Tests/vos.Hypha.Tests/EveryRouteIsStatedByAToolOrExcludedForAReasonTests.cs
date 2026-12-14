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

    private static Dictionary<string, IReadOnlyList<string>> RoutesStatedByTheServersTools()
    {
        using var services = new ServiceCollection()
            .AddPlatformServer(new MyceliumClient(ServerUnderTest.MyceliumUrl, ServerUnderTest.ApiKey))
            .Services.BuildServiceProvider();
        return services.GetServices<McpServerTool>().ToDictionary(
            tool => tool.ProtocolTool.Name,
            tool => (IReadOnlyList<string>)tool.Metadata.OfType<ReachesRouteAttribute>().Select(stated => stated.Route).ToList());
    }
}
