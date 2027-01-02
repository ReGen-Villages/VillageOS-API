namespace vos.Service.Shared.DagNode;

// Each is the word of a role, which binds the Thing standing for that kind of failure in the model.
public static class FailureKinds
{
    public const string SomethingChanged = "somethingChanged";
    public const string NotReached = "notReached";
    public const string RefusedByARule = "refusedByARule";
    public const string NoRight = "noRight";
}
