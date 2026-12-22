using vos.Service.Shared.Roles;

namespace vos.Service.Stomata.Services;

public static class StomataRoles
{
    public static readonly Role WindDirectionSector = new("windDirectionSector", RoleIdentity.Of("windDirectionSector"));
    public static readonly Role WindSpeedClass = new("windSpeedClass", RoleIdentity.Of("windSpeedClass"));
    public static readonly Role WindRoseCell = new("windRoseCell", RoleIdentity.Of("windRoseCell"));

    public static readonly IReadOnlyList<Role> WindRose = [WindDirectionSector, WindSpeedClass, WindRoseCell];

    public static readonly Role DesignStrategyGroup = new("designStrategyGroup", RoleIdentity.Of("designStrategyGroup"));

    public static readonly Role MonthOfTheYear = new("monthOfTheYear", RoleIdentity.Of("monthOfTheYear"));
    public static readonly Role MonthlyPrevailingWind = new("monthlyPrevailingWind", RoleIdentity.Of("monthlyPrevailingWind"));
    public static readonly Role ForMonth = new("forMonth", RoleIdentity.Of("forMonth"));
    public static readonly Role PrevailsFrom = new("prevailsFrom", RoleIdentity.Of("prevailsFrom"));

    public static readonly Role MonthlySun = new("monthlySun", RoleIdentity.Of("monthlySun"));

    public static readonly IReadOnlyList<Role> MonthlyWind = [MonthOfTheYear, MonthlyPrevailingWind, ForMonth, PrevailsFrom, PlatformRoles.Holding];
}
