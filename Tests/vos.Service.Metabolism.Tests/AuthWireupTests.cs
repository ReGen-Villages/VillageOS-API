using vos.Tests.Shared;

namespace vos.Service.Metabolism.Tests;

public class AuthWireupTests : AuthWiringTests<MetabolismWebApplicationFactory, Program>
{
    protected override string Audience => "metabolism-handler";

    protected override IReadOnlyList<(string Route, object? Body)> GuardedRoutes =>
    [
        ("/handle", new { relationshipId = "X" }),
        ("/shutdown", null),
    ];
}
