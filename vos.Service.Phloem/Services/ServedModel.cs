using System.Collections.Concurrent;

namespace vos.Service.Phloem.Services;

// Models share Thing identifiers, so what is read from one model is kept apart from every other model's.
internal sealed class ServedModel
{
    public ConcurrentDictionary<Guid, Guid> BoundByRole { get; } = new();
    public ConcurrentDictionary<string, Guid> ThingIdByName { get; } = new(StringComparer.Ordinal);
}
