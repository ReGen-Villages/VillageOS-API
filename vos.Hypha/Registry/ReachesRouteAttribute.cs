namespace vos.Hypha.Registry;

// Written as Mycelium's route table writes it, method first: "GET /api/things/{id:guid}".
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ReachesRouteAttribute(string route) : StatesRoutesAttribute
{
    public string Route { get; } = route;

    public override IReadOnlyList<ReachesRouteAttribute> Routes => [this];

    // Each mark holds the number of the work item that adds the route to Mycelium or removes it.
    public int NotOnMyceliumYet { get; init; }

    public int LeavingMycelium { get; init; }
}
