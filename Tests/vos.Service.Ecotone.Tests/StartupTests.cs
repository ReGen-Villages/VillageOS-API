using vos.Tests.Shared;

namespace vos.Service.Ecotone.Tests;

public class EcotoneWebApplicationFactory : ServiceWebApplicationFactory<Program>;

public class StartupTests : NodeServiceStartupTests<EcotoneWebApplicationFactory, Program>
{
    protected override string ServiceName => "Ecotone";
}

public class AuthWireupTests : AuthWiringTests<EcotoneWebApplicationFactory, Program>
{
    protected override string Audience => "ecotone-handler";

    protected override IReadOnlyList<(string Route, object? Body)> GuardedRoutes =>
    [
        ("/handle", new { runId = Guid.NewGuid(), nodeId = Guid.NewGuid() }),
        ("/shutdown", null),
    ];
}
