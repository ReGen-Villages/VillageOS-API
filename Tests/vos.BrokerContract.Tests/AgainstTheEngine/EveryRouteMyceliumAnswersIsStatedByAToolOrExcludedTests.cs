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

    internal static Dictionary<string, IReadOnlyList<string>> RoutesStatedByTheServersTools()
    {
        using var services = new ServiceCollection()
            .AddPlatformServer(new MyceliumClient(TheEngine.Url))
            .Services.BuildServiceProvider();
        return services.GetServices<McpServerTool>().ToDictionary(
            tool => tool.ProtocolTool.Name,
            tool => (IReadOnlyList<string>)tool.Metadata.OfType<ReachesRouteAttribute>().Select(stated => stated.Route).ToList());
    }
}
