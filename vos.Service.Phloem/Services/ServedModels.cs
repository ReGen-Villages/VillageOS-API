using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using vos.Service.Phloem.Execution;
using vos.Service.Shared;

namespace vos.Service.Phloem.Services;

// The launching model is served under the launch credential, and each model handed over later under its own token.
public sealed class ServedModels
{
    private readonly ConcurrentDictionary<Guid, ServedModel> _byModel = new();
    private readonly ModelTokens _tokens;
    private readonly Guid _launchModelId;
    private readonly BeginningGate? _launchBeginnings;

    public ServedModels(ModelTokens tokens, Guid launchModelId = default, BeginningGate? launchBeginnings = null)
    {
        _tokens = tokens;
        _launchModelId = launchModelId;
        _launchBeginnings = launchBeginnings;
        tokens.ModelDropped += modelId => _ = EndAsync(modelId);
    }

    public static Guid LaunchModelOf(LaunchToken? launchToken) => ModelScopedBearer.Read(launchToken?.Current)?.ModelId ?? Guid.Empty;

    public ServedModel OfTheWorkInHand() => Of(ModelScopedBearer.Read(MyceliumModelToken.Current)?.ModelId ?? _launchModelId);

    public ModelClock ClockOfTheWorkInHand(ModelClock launchClock) => OfTheWorkInHand().Clock ?? launchClock;

    public ServedModel HandedOver(Guid modelId)
    {
        var model = Of(modelId);
        model.Beginnings = new BeginningGate();
        return model;
    }

    // A dropped model is not added back, so work still in hand under its token starts nothing that outlives the drop.
    private ServedModel Of(Guid modelId)
    {
        if (!_tokens.HasDropped(modelId)) return _byModel.GetOrAdd(modelId, NewModel);

        var dropped = NewModel(modelId);
        _ = dropped.EndAsync();
        return dropped;
    }

    private ServedModel NewModel(Guid modelId) => modelId == _launchModelId
        ? new ServedModel(modelId, _launchBeginnings ?? BeginningGate.Open(), clock: null)
        : new ServedModel(modelId, BeginningGate.Open(), new ModelClock());

    private Task EndAsync(Guid modelId) =>
        _byModel.TryRemove(modelId, out var model) ? model.EndAsync() : Task.CompletedTask;

    public IEnumerable<ServedModel> All => _byModel.Values;

    public string? HeldTokenOf(ServedModel model) => _tokens.For(model.ModelId);

    public async Task ForEachAsync(Func<Task> work)
    {
        var failures = new List<Exception>();
        foreach (var token in TokenOfEachModel())
        {
            try
            {
                if (token is null) await work();
                else await MyceliumModelToken.ActingForAsync(token, work);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception failure)
            {
                failures.Add(failure);
            }
        }
        if (failures.Count == 1) ExceptionDispatchInfo.Throw(failures[0]);
        if (failures.Count > 1) throw new AggregateException(failures);
    }

    private IEnumerable<string?> TokenOfEachModel()
    {
        var handedOver = _tokens.Held.Where(held => held.ModelId != _launchModelId).Select(held => (string?)held.Token);
        return _tokens.HasDropped(_launchModelId) ? handedOver : handedOver.Prepend(null);
    }
}
