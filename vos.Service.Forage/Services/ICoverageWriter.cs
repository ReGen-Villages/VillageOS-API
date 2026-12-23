namespace vos.Service.Forage.Services;

public sealed record CoverageRecord(Guid Id, string Name, IReadOnlyList<(Guid Predicate, Guid Target)> Relationships);

// An interface so what the ledger decides can be tested without a gateway in the way.
public interface ICoverageWriter
{
    // The records and their relationships go in one write, so a record is never left reaching nothing. False where the
    // model refused it: nothing was recorded at all, so the calls stay outstanding.
    Task<bool> WriteCoverageAsync(IReadOnlyList<CoverageRecord> records, CancellationToken cancellationToken);

    Task<bool> RelateAsync(Guid subjectId, Guid predicateId, Guid targetId, CancellationToken cancellationToken);

    Task<bool> WriteFactAsync(Guid thingId, string property, object? value, CancellationToken cancellationToken);
}
