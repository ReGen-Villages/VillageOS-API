using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Tests.Shared;

namespace vos.Service.Phloem.Tests;

public sealed class PhloemOverAnEmptyModel : ServiceWebApplicationFactory<Program>
{
    protected override void ReplaceServices(IServiceCollection services)
    {
        services.RemoveAll<IMyceliumGateway>();
        services.AddSingleton<IMyceliumGateway>(new FakeGateway(new PipelineGraph(new Dictionary<Guid, GraphThing>(), [])));
    }
}

public class AuthWireupTests : AuthWiringTests<PhloemOverAnEmptyModel, Program>
{
    protected override string Audience => "phloem-handler";

    protected override IReadOnlyList<(string Route, object? Body)> GuardedRoutes =>
    [
        ("/handle", new { pipelineName = "X" }),
        ("/shutdown", null),
    ];
}
