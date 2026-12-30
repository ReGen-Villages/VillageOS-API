using vos.Hypha.Registry;

namespace vos.Hypha.Tools.Pages;

public sealed class ReachesPageReadRoutesAttribute : StatesRoutesAttribute
{
    public override IReadOnlyList<ReachesRouteAttribute> Routes =>
    [
        new("GET /api/models"),
        new("GET /api/things"),
        new("POST /api/snapshots"),
        new(PageReadRoutes.ThingsInAStateRoute),
        new(PageReadRoutes.RangesOfAThingRoute),
        new(PageReadRoutes.AggregateRoute),
        new(PageReadRoutes.ReduceRoute),
        new(PageReadRoutes.ServiceEndpointRoute),
    ];
}
