using vos.Service.Shared.Subscriptions;

namespace vos.Service.Stomata.Services;

public sealed class MonthlyPrevailingWinds
{
    public const string HasPredicateName = "has";
    public const string OrderProperty = "order";

    public static Guid RowOf(Guid study, Guid month) => throw new NotImplementedException();

    public static MonthlyPrevailingWinds? From(SnapshotDocument snapshot, Guid study, out string? lacking) => throw new NotImplementedException();

    public object? Write(string studyName, IReadOnlyDictionary<int, Guid> sectorByMonth) => throw new NotImplementedException();
}
