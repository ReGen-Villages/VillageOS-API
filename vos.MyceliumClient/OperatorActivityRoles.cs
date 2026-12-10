namespace vos.PlatformClient;

// The version 5 identifiers of the words signInActivity, signOutActivity and actionActivity, so every model declares
// the same role Things.
public static class OperatorActivityRoles
{
    public static readonly Guid SignInActivity = new("4761258e-d7ed-5cb7-863a-bcf9895b1771");
    public static readonly Guid SignOutActivity = new("7ae49028-1f5a-50e8-8f09-ea5cd5a14400");
    public static readonly Guid ActionActivity = new("375fe074-c0ad-5891-a8ae-17e6933d1198");
}
