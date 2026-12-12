namespace vos.Hypha.Registry;

// Written as Mycelium's route table writes it, method first: "GET /api/things/{id:guid}".
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ReachesRouteAttribute(string route) : Attribute
{
    public string Route { get; } = route;
}
