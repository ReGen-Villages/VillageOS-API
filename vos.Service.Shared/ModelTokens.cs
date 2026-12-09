using System.Collections.Concurrent;

namespace vos.Service.Shared;

// A service shared by several models holds one token for each, and calls back into a model only with that model's own.
public sealed class ModelTokens
{
    private readonly ConcurrentDictionary<Guid, string> _byModel = new();

    public string? For(Guid modelId) => _byModel.TryGetValue(modelId, out var token) ? token : null;

    public IEnumerable<(Guid ModelId, string Token)> Held => _byModel.Select(held => (held.Key, held.Value));

    public void Hold(ModelScopedBearer bearer) => _byModel[bearer.ModelId] = bearer.Token;
}
