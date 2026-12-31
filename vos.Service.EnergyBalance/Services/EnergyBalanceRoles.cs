using vos.Service.Shared.Roles;

namespace vos.Service.EnergyBalance.Services;

public static class EnergyBalanceRoles
{
    public static readonly Role DayHour = Named("dayHour");
    public static readonly Role RooftopSolar = Named("rooftopSolar");
    public static readonly Role Agrivoltaics = Named("agrivoltaics");
    public static readonly Role WindTurbines = Named("windTurbines");
    public static readonly Role EnergyStorage = Named("energyStorage");

    public static readonly IReadOnlyList<Role> Elements = [RooftopSolar, Agrivoltaics, WindTurbines, EnergyStorage];

    private static Role Named(string word) => new(word, RoleIdentity.Of(word));
}
