using System.Collections.Concurrent;
using vos.Service.Auth;

namespace vos.Service.Shared;

// A service shared by several models holds one token for each, and calls back into a model only with that model's own.
public sealed class ModelTokens
{
    private readonly ConcurrentDictionary<Guid, ModelScopedBearer> _byModel = new();
    private readonly ConcurrentDictionary<Guid, bool> _dropped = new();
    private readonly LaunchToken? _launchToken;
    private readonly Lock _changing = new();

    public ModelTokens(LaunchToken? launchToken = null)
    {
        if (LaunchBearerOf(launchToken) is not { } launched) return;

        _launchToken = launchToken;
        LaunchModelId = launched.ModelId;
        _byModel[launched.ModelId] = launched;
    }

    public static Guid LaunchModelOf(LaunchToken? launchToken) => LaunchBearerOf(launchToken)?.ModelId ?? Guid.Empty;

    private static ModelScopedBearer? LaunchBearerOf(LaunchToken? launchToken) =>
        launchToken is not null && IsServiceToken(launchToken.Current) ? ModelScopedBearer.Read(launchToken.Current) : null;

    internal Guid? LaunchModelId { get; }

    public string? For(Guid modelId) => _byModel.TryGetValue(modelId, out var held) ? held.Token : null;

    public IEnumerable<(Guid ModelId, string Token)> Held => _byModel.Select(held => (held.Key, held.Value.Token));

    internal IReadOnlyList<ModelScopedBearer> Bearers => _byModel.Values.ToList();

    public bool HasDropped(Guid modelId) => _dropped.ContainsKey(modelId);

    public event Action<ModelScopedBearer>? ModelHeld;

    public event Action<Guid>? ModelDropped;

    public void Hold(ModelScopedBearer bearer)
    {
        bool newlyHeld;
        lock (_changing)
        {
            newlyHeld = !_byModel.ContainsKey(bearer.ModelId);
            _byModel[bearer.ModelId] = bearer;
            _dropped.TryRemove(bearer.ModelId, out _);
            ReplaceTheLaunchTokenWhenForTheLaunchModel(bearer);
        }
        if (newlyHeld) ModelHeld?.Invoke(bearer);
    }

    internal bool Replace(ModelScopedBearer presented, ModelScopedBearer replacement)
    {
        lock (_changing)
        {
            if (!_byModel.TryUpdate(presented.ModelId, replacement, presented))
                return false;

            ReplaceTheLaunchTokenWhenForTheLaunchModel(replacement);
            return true;
        }
    }

    // A hand-over may have replaced the presented token while the broker was asked about it, and the newer one stays.
    public bool Drop(ModelScopedBearer presented)
    {
        lock (_changing)
        {
            if (!_byModel.TryRemove(KeyValuePair.Create(presented.ModelId, presented)))
                return false;

            _dropped[presented.ModelId] = true;
        }
        ModelDropped?.Invoke(presented.ModelId);
        return true;
    }

    private void ReplaceTheLaunchTokenWhenForTheLaunchModel(ModelScopedBearer bearer)
    {
        if (bearer.ModelId == LaunchModelId)
            _launchToken!.Replace(bearer.Token);
    }

    private static bool IsServiceToken(string token) =>
        JwtPayload.Read(token) is { } payload
        && payload.TryGetProperty(VosClaims.TokenType, out var type)
        && type.GetString() == VosClaims.ServiceTokenType;
}
