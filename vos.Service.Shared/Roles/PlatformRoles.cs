namespace vos.Service.Shared.Roles;

// The roles any template may bind for relationships every service reads, whatever the model is about.
public static class PlatformRoles
{
    public static readonly Role Licence = new("licence", new("bfb62f83-4059-5c4d-93bb-2f2cee7a4e6f"));
    public static readonly Role Holding = new("holding", new("d04c93e4-ff1c-50f8-92bb-facbf2c208ff"));
    public static readonly Role SharedBetweenGroups = new("sharedBetweenGroups", new("71a1cb8c-47ee-50a1-a6d2-b96e82e2f870"));

    public static readonly IReadOnlyList<Role> All = [Licence, Holding, SharedBetweenGroups];
}
