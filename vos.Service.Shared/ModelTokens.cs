using System.Collections.Concurrent;

namespace vos.Service.Shared;

// A service shared by several models holds one token for each, and calls back into a model only with that model's own.
public sealed class ModelTokens
{
    private readonly ConcurrentDictionary<Guid, string> _byModel = new();

    public string? For(Guid modelId) => _byModel.TryGetValue(modelId, out var token) ? token : null;

    internal void Hold(ModelScopedBearer bearer) => _byModel[bearer.ModelId] = bearer.Token;
}
