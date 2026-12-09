using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using vos.Service.Phloem.Execution;
using vos.Service.Shared;

namespace vos.Service.Phloem.Services;

// The launching model is served under the launch credential, and each model handed over later under its own token.
public sealed class ServedModels(ModelTokens tokens, Guid launchModelId = default, BeginningGate? launchBeginnings = null)
{
    private readonly ConcurrentDictionary<Guid, ServedModel> _byModel = new();

    public ServedModel OfTheWorkInHand() => Of(ModelScopedBearer.Read(MyceliumModelToken.Current)?.ModelId ?? launchModelId);

    public ModelClock ClockOfTheWorkInHand(ModelClock launchClock) => new();

    public BeginningGate HandedOver(Guid modelId)
    {
        var beginnings = new BeginningGate();
        Of(modelId).Beginnings = beginnings;
        return beginnings;
    }

    private ServedModel Of(Guid modelId) =>
        _byModel.GetOrAdd(modelId, model => new ServedModel(model,
            model == launchModelId ? launchBeginnings ?? BeginningGate.Open() : BeginningGate.Open()));

    public IEnumerable<ServedModel> All => _byModel.Values;

    public string? HeldTokenOf(ServedModel model) => tokens.For(model.ModelId);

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
        var handedOver = tokens.Held.Where(held => held.ModelId != launchModelId).Select(held => (string?)held.Token);
        return tokens.HasDropped(launchModelId) ? handedOver : handedOver.Prepend(null);
    }
}
