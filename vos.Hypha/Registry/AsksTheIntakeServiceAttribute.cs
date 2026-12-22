namespace vos.Hypha.Registry;

// Such a tool calls the intake service instead of Mycelium, so it names no model and states no route of Mycelium's.
public sealed class AsksTheIntakeServiceAttribute : ListingConditionAttribute
{
    public override ValueTask<bool> HoldsForAsync(Caller caller, IServiceProvider services) => ValueTask.FromResult(false);
}
