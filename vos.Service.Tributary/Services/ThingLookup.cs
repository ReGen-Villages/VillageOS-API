namespace vos.Service.Tributary.Services;

// A failed lookup is told apart from an absent Thing, because a caller that read a failure as absence would create a second Thing.
public readonly record struct ThingLookup(MyceliumClient.MyceliumThing? Thing, string? Failure, bool CanBeTriedAgain = false)
{
    public static readonly ThingLookup Absent = new(null, null);

    public static ThingLookup Found(MyceliumClient.MyceliumThing thing) => new(thing, null);

    public static ThingLookup Failed(string reason, bool canBeTriedAgain) => new(null, reason, canBeTriedAgain);
}
