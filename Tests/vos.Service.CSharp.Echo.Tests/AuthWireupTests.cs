using vos.Tests.Shared;

namespace vos.Service.CSharp.Echo.Tests;

public sealed class EchoWebApplicationFactory : ServiceWebApplicationFactory<Program>;

public class AuthWireupTests : AuthWiringTests<EchoWebApplicationFactory, Program>
{
    protected override string Audience => "echo-handler";

    protected override IReadOnlyList<(string Route, object? Body)> GuardedRoutes =>
    [
        ("/handle", new { inputs = new { } }),
        ("/demo/write-kinds", new { }),
        ("/demo/subscribe", new { }),
        ("/shutdown", null),
    ];
}
