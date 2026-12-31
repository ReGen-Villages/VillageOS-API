namespace vos.Hypha.Registry;

[AttributeUsage(AttributeTargets.Method)]
public abstract class StatesRoutesAttribute : Attribute
{
    public abstract IReadOnlyList<ReachesRouteAttribute> Routes { get; }
}
