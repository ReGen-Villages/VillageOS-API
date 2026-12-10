using vos.Tests.Shared;

namespace vos.Service.Xylem.Tests;

public class AuthWireupTests : AuthWiringTests<XylemWebApplicationFactory, Program>
{
    protected override string Audience => "xylem-handler";

    protected override IReadOnlyList<(string Route, object? Body)> GuardedRoutes =>
    [
        ("/ingest", null),
        ("/shutdown", null),
    ];
}
