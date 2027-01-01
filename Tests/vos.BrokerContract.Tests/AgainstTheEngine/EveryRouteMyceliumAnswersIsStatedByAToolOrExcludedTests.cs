using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using vos.Hypha;
using vos.Hypha.Registry;
using vos.PlatformClient;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class EveryRouteMyceliumAnswersIsStatedByAToolOrExcludedTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public EveryRouteMyceliumAnswersIsStatedByAToolOrExcludedTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public void No_route_Mycelium_answers_is_left_with_no_tool_and_no_exclusion()
    {
        var routes = _engine.Routes;

        routes.Should().Contain("GET /api/time", "the host's table must be read, or the test passes over nothing");
        RouteCoverage.Missing(routes, RoutesStatedByTheServersTools(), RouteCoverage.ShippedExclusions()).Should().BeEmpty();
    }

    [FactAgainstTheEngine]
    public void No_tool_and_no_exclusion_names_a_route_Mycelium_does_not_have_unless_it_is_marked()
    {
        var listed = EveryListedRoute();

        listed.Should().Contain(entry => entry.Route == "POST /api/time", "the exclusions must be read, or the test passes over nothing");
        RouteCoverage.NotOnMycelium(_engine.Routes, listed).Should().BeEmpty();
    }

    // VillageOS's pipeline shows each line of this file as a warning. A failure here would stop the pull request that adds the route.
    [FactAgainstTheEngine]
    public void Each_mark_to_remove_is_written_for_the_build_to_warn_about()
    {
        var warnings = Path.Combine(AppContext.BaseDirectory, "route-marks-to-remove.txt");

        File.WriteAllLines(warnings, RouteCoverage.MarksToRemove(_engine.Routes, EveryListedRoute()));

        File.Exists(warnings).Should().BeTrue();
    }

    internal static Dictionary<string, IReadOnlyList<string>> RoutesStatedByTheServersTools() =>
        StatedByTheServersTools().ToDictionary(
            tool => tool.Key, tool => (IReadOnlyList<string>)tool.Value.Select(stated => stated.Route).ToList());

    private static List<ListedRoute> EveryListedRoute() =>
    [
        .. StatedByTheServersTools().SelectMany(tool => tool.Value.Select(stated => new ListedRoute(
            tool.Key,
            stated.Route,
            stated.NotOnMyceliumYet == 0 ? null : stated.NotOnMyceliumYet,
            stated.LeavingMycelium == 0 ? null : stated.LeavingMycelium))),
        .. RouteCoverage.Listed(RouteCoverage.ShippedExclusions()),
    ];

    private static Dictionary<string, List<ReachesRouteAttribute>> StatedByTheServersTools()
    {
        using var services = new ServiceCollection()
            .AddPlatformServer(new MyceliumClient(TheEngine.Url))
            .Services.BuildServiceProvider();
        return services.GetServices<McpServerTool>().ToDictionary(
            tool => tool.ProtocolTool.Name,
            tool => tool.Metadata.OfType<StatesRoutesAttribute>().SelectMany(statement => statement.Routes).ToList());
    }
}
