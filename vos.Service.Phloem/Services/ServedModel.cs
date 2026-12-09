using System.Collections.Concurrent;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;

namespace vos.Service.Phloem.Services;

// Models share Thing identifiers, so what is read from one model is kept apart from every other model's.
public sealed class ServedModel(Guid modelId, BeginningGate beginnings)
{
    internal Guid ModelId { get; } = modelId;

    internal BeginningGate Beginnings { get; set; } = beginnings;

    internal ConcurrentDictionary<Guid, Guid> BoundByRole { get; } = new();
    internal ConcurrentDictionary<string, Guid> ThingIdByName { get; } = new(StringComparer.Ordinal);

    internal HeldCadences Cadences { get; } = new();
    internal object FollowLock { get; } = new();
    internal Task? FollowingCadences { get; set; }

    internal Dictionary<Guid, string> ReportedCadences { get; } = new();
    internal (DateTimeOffset Model, DateTimeOffset Real)? LastCadenceLook { get; set; }

    internal WaitDeadlines Deadlines { get; } = new();
}
