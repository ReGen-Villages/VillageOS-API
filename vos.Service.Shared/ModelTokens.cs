using System.Collections.Concurrent;
using vos.Service.Auth;

namespace vos.Service.Shared;

// A service shared by several models holds one token for each, and calls back into a model only with that model's own.
public sealed class ModelTokens
{
    private readonly ConcurrentDictionary<Guid, ModelScopedBearer> _byModel = new();
    private readonly ConcurrentDictionary<Guid, bool> _dropped = new();
    private readonly LaunchToken? _launchToken;

    public ModelTokens(LaunchToken? launchToken = null)
    {
        if (launchToken is null || !IsServiceToken(launchToken.Current)
            || ModelScopedBearer.Read(launchToken.Current) is not { } launched)
            return;

        _launchToken = launchToken;
        LaunchModelId = launched.ModelId;
        _byModel[launched.ModelId] = launched;
    }

    internal Guid? LaunchModelId { get; }

    public string? For(Guid modelId) => _byModel.TryGetValue(modelId, out var held) ? held.Token : null;

    public IEnumerable<(Guid ModelId, string Token)> Held => _byModel.Select(held => (held.Key, held.Value.Token));

    internal IReadOnlyList<ModelScopedBearer> Bearers => _byModel.Values.ToList();

    public bool HasDropped(Guid modelId) => _dropped.ContainsKey(modelId);

    public void Hold(ModelScopedBearer bearer)
    {
        _byModel[bearer.ModelId] = bearer;
        _dropped.TryRemove(bearer.ModelId, out _);
    }

    internal bool Replace(ModelScopedBearer presented, ModelScopedBearer replacement)
    {
        if (!_byModel.TryUpdate(presented.ModelId, replacement, presented))
            return false;

        if (presented.ModelId == LaunchModelId)
            _launchToken!.Replace(replacement.Token);
        return true;
    }

    public bool Drop(ModelScopedBearer presented)
    {
        if (!_byModel.TryRemove(presented.ModelId, out _))
            return false;

        _dropped[presented.ModelId] = true;
        return true;
    }

    private static bool IsServiceToken(string token) =>
        JwtPayload.Read(token) is { } payload
        && payload.TryGetProperty(VosClaims.TokenType, out var type)
        && type.GetString() == VosClaims.ServiceTokenType;
}
