using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Services;
using Xunit;
using vos.Service.Shared;
using vos.Service.Shared.Roles;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class PhloemReadsARunsSubjectTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public PhloemReadsARunsSubjectTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task A_subject_the_engine_holds_is_read_with_its_name_and_one_it_does_not_hold_is_none()
    {
        var name = $"Reservoir {Guid.NewGuid():N}";
        var held = await _engine.DeclareAsync(name);
        var gateway = new MyceliumGateway(_engine.ClientFactory, NullLogger<MyceliumGateway>.Instance, TheEngine.Url, new ModelClock(), new LaunchToken(_engine.AdminToken));

        (await gateway.SubjectAsync(held, CancellationToken.None)).Should().Be(new RunSubject(held, name));
        (await gateway.SubjectAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
    }

    [FactAgainstTheEngine]
    public async Task Bug10814_a_subject_whose_kind_becomes_protected_is_not_taken_for_deleted()
    {
        var gateway = await AGatewayWithAServicesTokenAsync();
        var kind = await _engine.DeclareAsync($"Catchment {Guid.NewGuid():N}", isArchetype: true);
        var subject = await _engine.DeclareAsync($"Catchment north {Guid.NewGuid():N}");
        await _engine.RelateAsync(subject, await _engine.DeclareOnceAsync("is"), kind);
        (await gateway.SubjectAsync(subject, CancellationToken.None)).Should().NotBeNull();

        await ProtectAsync(kind);

        (await gateway.SubjectAsync(subject, CancellationToken.None)).Should().BeNull("the service may no longer read it");
        (await gateway.IsDeletedAsync(subject, CancellationToken.None)).Should().BeFalse();
    }

    [FactAgainstTheEngine]
    public async Task A_deleted_subject_is_deleted_and_one_that_stands_is_not()
    {
        var gateway = await AGatewayWithAServicesTokenAsync();
        var subject = await _engine.DeclareAsync($"Spring {Guid.NewGuid():N}");
        (await gateway.IsDeletedAsync(subject, CancellationToken.None)).Should().BeFalse();

        (await _engine.Admin.DeleteAsync($"/api/things/{subject}")).EnsureSuccessStatusCode();

        (await gateway.IsDeletedAsync(subject, CancellationToken.None)).Should().BeTrue();
    }

    private async Task<MyceliumGateway> AGatewayWithAServicesTokenAsync() =>
        new(_engine.ClientFactory, NullLogger<MyceliumGateway>.Instance, TheEngine.Url, new ModelClock(),
            new LaunchToken(await _engine.ServiceTokenAsync("pipeline engine")));

    private static readonly Role ProtectedCategory = new("protectedCategory", RoleIdentity.Of("protectedCategory"));

    private async Task ProtectAsync(Guid kind) =>
        await _engine.RelateAsync(kind, await _engine.DeclareOnceAsync("is"),
            await _engine.PlayingAsync(ProtectedCategory, "Protected category", isArchetype: true));
}
