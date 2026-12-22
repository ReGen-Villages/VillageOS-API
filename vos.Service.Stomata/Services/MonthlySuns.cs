using vos.Service.Shared.Subscriptions;
using vos.StableIdentifiers;

namespace vos.Service.Stomata.Services;

public sealed class MonthlySuns
{
    public const string NoonHeightProperty = "noonHeightDegrees";
    public const string SunriseBearingProperty = "sunriseBearingDegrees";
    public const string SunsetBearingProperty = "sunsetBearingDegrees";
    public const string SunriseHourProperty = "sunriseHour";
    public const string SunsetHourProperty = "sunsetHour";

    public static Guid RowOf(Guid site, Guid month) => StableIdentifier.DeriveVersion5(site, $"monthlySun:{month}");

    public static SubscriptionSelector Selector(IEnumerable<Guid> rows) => new() { Ids = [.. rows], IncludeRelationships = true };
}
