using vos.Tests.Shared;

namespace vos.Service.Phyllotaxis.Tests;

public class PhyllotaxisWebApplicationFactory : ServiceWebApplicationFactory<Program>;

public class StartupTests : NodeServiceStartupTests<PhyllotaxisWebApplicationFactory, Program>
{
    protected override string ServiceName => "Phyllotaxis";
}

public class AuthWireupTests : AuthWiringTests<PhyllotaxisWebApplicationFactory, Program>
{
    protected override string Audience => "phyllotaxis-handler";

    protected override IReadOnlyList<(string Route, object? Body)> GuardedRoutes =>
    [
        ("/handle", new { runId = Guid.NewGuid(), nodeId = Guid.NewGuid() }),
        ("/shutdown", null),
    ];
}
