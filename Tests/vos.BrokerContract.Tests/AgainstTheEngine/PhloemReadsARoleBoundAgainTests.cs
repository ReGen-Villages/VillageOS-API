using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// Only the engine can say whether the cadence stream carries a role being bound to another Thing while Phloem runs.
public class PhloemReadsARoleBoundAgainTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public PhloemReadsARoleBoundAgainTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task After_the_stopping_role_is_bound_to_another_predicate_a_relationship_along_it_is_read_as_a_stop()
    {
        await _engine.DeclareOnceAsync(PlatformPredicates.Is);
        var binds = await _engine.DeclareOnceAsync(ModelNames.Binds);
        await _engine.BindOnceAsync(PipelineRoles.Cadence, await _engine.DeclareAsync("Cadence", isArchetype: true));
        var first = await _engine.DeclareAsync($"stops {Guid.NewGuid():N}");
        var second = await _engine.DeclareAsync($"halts {Guid.NewGuid():N}");
        var target = await _engine.DeclareAsync($"Reservoir {Guid.NewGuid():N}");
        var request = await _engine.DeclareAsync($"Stop request {Guid.NewGuid():N}");
        await _engine.DeclareAsync($"{PipelineRoles.RunStopping.Word} role", identifier: PipelineRoles.RunStopping.Id);
        var firstBinding = await RelateAsync(PipelineRoles.RunStopping.Id, binds, first);
        var alongFirst = await RelateAsync(request, first, target);

        await using var gateway = new MyceliumGateway(_engine.ClientFactory, NullLogger<MyceliumGateway>.Instance, TheEngine.Url,
            new ModelClock(), new LaunchToken(_engine.AdminToken));
        (await gateway.ReadStopDeliveryAsync(alongFirst, CancellationToken.None)).Should().Be(StopDelivery.NotYetAnswered);
        (await gateway.CadencesAsync(CancellationToken.None)).Should().NotContain(cadence => cadence.Id == PipelineRoles.RunStopping.Id);

        (await _engine.Admin.DeleteAsync($"/api/relationships/{firstBinding}")).EnsureSuccessStatusCode();
        await RelateAsync(PipelineRoles.RunStopping.Id, binds, second);
        var alongSecond = await RelateAsync(request, second, target);

        await Settle.UntilAsync(
            async () => await gateway.ReadStopDeliveryAsync(alongSecond, CancellationToken.None) == StopDelivery.NotYetAnswered,
            "a relationship along the predicate the role is bound to now is read as a stop");
    }

    private async Task<Guid> RelateAsync(Guid subjectId, Guid predicateId, Guid targetId)
    {
        var related = await _engine.Admin.PostAsJsonAsync("/api/relationships", new { subjectId, predicateId, targetId });
        related.EnsureSuccessStatusCode();
        return (await related.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Id").GetGuid();
    }
}
