using vos.Service.Shared;

namespace vos.Service.Phloem.Services;

public sealed class ServedModels(ModelTokens tokens, Guid launchModelId = default)
{
    public Task ForEachAsync(Func<Task> work) => work();
}
