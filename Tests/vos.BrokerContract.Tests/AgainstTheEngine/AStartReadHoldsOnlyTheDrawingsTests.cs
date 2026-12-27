using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Phloem.Execution;
using vos.Service.Phloem.Model;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

// The model here binds standsFor to a predicate its other Things use too, which a model may do.
public class AStartReadHoldsOnlyTheDrawingsTests : IClassFixture<TheEngine>
{
    private readonly TheEngine _engine;

    public AStartReadHoldsOnlyTheDrawingsTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task A_start_reads_no_Thing_that_only_shares_what_the_arriving_Thing_relates_to()
    {
        var drawings = await StartDrawings.InAsync(_engine);
        var catchment = await _engine.DeclareAsync("a shared catchment");
        var sharing = await drawings.ReservoirsReferencingAsync(catchment, 20);
        var arriving = (await drawings.ReservoirsReferencingAsync(catchment, 1)).Single();
        var transport = new RecordingSnapshots(_engine.Transport);

        var resolution = await drawings.StarterThrough(transport).ResolveAsync(drawings.Connection, null, arriving, CancellationToken.None);

        resolution.PipelineId.Should().Be(drawings.ForTheConnection);
        transport.ThingsRead().Should().NotContain(sharing);
        transport.RelationshipSubjectsRead().Should().NotContain(sharing);
    }

    [FactAgainstTheEngine]
    public async Task A_start_node_of_a_kind_beneath_the_start_kind_starts_its_pipeline()
    {
        var drawings = await StartDrawings.InAsync(_engine);
        var connection = await drawings.ConnectionAsync("valve opened");
        var kindBeneath = await drawings.KindBeneathTheStartKindAsync();
        var pipeline = await drawings.PublishedAsync("drawn with a kind beneath", kindBeneath, connection);

        var resolution = await drawings.StarterThrough(_engine.Transport).ResolveAsync(connection, null, null, CancellationToken.None);

        resolution.PipelineId.Should().Be(pipeline);
    }
}

public sealed class RecordingSnapshots(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    private readonly List<(string Asked, byte[] Answered)> _reads = new();

    public IReadOnlyList<(string Asked, byte[] Answered)> Reads
    {
        get { lock (_reads) return _reads.ToList(); }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var snapshot = request.RequestUri!.AbsolutePath == "/api/snapshots";
        var asked = snapshot ? await request.Content!.ReadAsStringAsync(cancellationToken) : string.Empty;
        var response = await base.SendAsync(request, cancellationToken);
        if (!snapshot) return response;
        await response.Content.LoadIntoBufferAsync(cancellationToken);
        var answered = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        lock (_reads) _reads.Add((asked, answered));
        return response;
    }

    public IReadOnlyList<Guid> ThingsRead() => Read("things", "id");

    public IReadOnlyList<Guid> RelationshipSubjectsRead() => Read("relationships", "subjectId");

    private List<Guid> Read(string list, string identifier) =>
        Reads.SelectMany(read =>
        {
            using var answer = JsonDocument.Parse(read.Answered);
            return Field(Field(answer.RootElement, "snapshot"), list).EnumerateArray().Select(entry => Field(entry, identifier).GetGuid()).ToList();
        }).ToList();

    private static JsonElement Field(JsonElement holder, string name) =>
        holder.EnumerateObject().First(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
}

public sealed class StartDrawings
{
    private readonly TheEngine _engine;
    private Guid _is, _has, _references, _connectionKind;

    private StartDrawings(TheEngine engine) => _engine = engine;

    public Guid Connection { get; private set; }
    public Guid ForTheConnection { get; private set; }

    public static async Task<StartDrawings> InAsync(TheEngine engine)
    {
        var drawings = new StartDrawings(engine)
        {
            _is = await engine.DeclareOnceAsync(PlatformPredicates.Is),
            _has = await engine.DeclareOnceAsync(ModelNames.Has),
        };
        await engine.DeclareOnceAsync(ModelNames.Binds);
        await engine.BindOnceAsync(PlatformRoles.Holding, drawings._has);
        await engine.PlayingAsync(PipelineRoles.Pipeline, "Pipeline", isArchetype: true);
        await engine.PlayingAsync(PipelineRoles.PipelineInput, "PipelineInput", isArchetype: true);
        await engine.PlayingAsync(PipelineRoles.MessageKind, "MessageKind", isArchetype: true);
        await engine.PlayingAsync(PipelineRoles.ExternalSystem, "ExternalSystem", isArchetype: true);
        await engine.PlayingAsync(PipelineRoles.StateWatch, "watches");
        drawings._references = await engine.PlayingAsync(PipelineRoles.StandsFor, "references");
        drawings._connectionKind = await engine.PlayingAsync(PipelineRoles.Connection, "PlatformServiceConnection", isArchetype: true);
        drawings.Connection = await drawings.ConnectionAsync("reservoir filled");
        drawings.ForTheConnection = await drawings.PublishedAsync("answers a filled reservoir", null, drawings.Connection);
        return drawings;
    }

    public PipelineStarter StarterThrough(HttpMessageHandler transport) =>
        new(new MyceliumGateway(new PerCallHttpClientFactory(transport), NullLogger<MyceliumGateway>.Instance, TheEngine.Url, new ModelClock(),
            new LaunchToken(_engine.AdminToken)));

    public Task<Guid> ConnectionAsync(string name) => MemberAsync(name, _connectionKind);

    public async Task<Guid> MessageKindAsync(string name) => await MemberAsync(name, await _engine.TheOnlyThingNamedAsync("MessageKind"));

    public async Task<Guid> ExternalSystemAsync(string name) => await MemberAsync(name, await _engine.TheOnlyThingNamedAsync("ExternalSystem"));

    public async Task<Guid> StateWatchedByAsync(Guid connection)
    {
        var state = await _engine.DeclareAsync($"a watched state {Guid.NewGuid():N}");
        await _engine.RelateAsync(connection, await _engine.TheOnlyThingNamedAsync("watches"), state);
        return state;
    }

    public async Task<Guid> KindBeneathTheStartKindAsync()
    {
        var kind = await _engine.DeclareAsync($"TimedInput{Guid.NewGuid():N}", isArchetype: true);
        await _engine.RelateAsync(kind, _is, await _engine.TheOnlyThingNamedAsync("PipelineInput"));
        return kind;
    }

    public Task<Guid> PublishedAsync(string name, Guid? startKind, params Guid[] standsFor) => DrawnAsync(name, true, startKind, standsFor);

    public async Task<Guid> DrawnAsync(string name, bool published, Guid? startKind, params Guid[] standsFor)
    {
        var pipeline = await _engine.DeclareAsync($"{name} {Guid.NewGuid():N}",
            properties: new Dictionary<string, object?> { [ModelNames.Published] = published });
        await _engine.RelateAsync(pipeline, _is, await _engine.TheOnlyThingNamedAsync("Pipeline"));
        var start = await MemberAsync($"{name} · start", startKind ?? await _engine.TheOnlyThingNamedAsync("PipelineInput"));
        await _engine.RelateAsync(pipeline, _has, start);
        foreach (var stood in standsFor) await _engine.RelateAsync(start, _references, stood);
        return pipeline;
    }

    public async Task<Guid> ArrivingAsync(params Guid[] relatesTo)
    {
        var arriving = await _engine.DeclareAsync($"an arriving Thing {Guid.NewGuid():N}");
        foreach (var related in relatesTo) await _engine.RelateAsync(arriving, _references, related);
        return arriving;
    }

    public async Task<IReadOnlyList<Guid>> ReservoirsReferencingAsync(Guid shared, int count, string description = "a reservoir")
    {
        var made = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
        await Parallel.ForEachAsync(made, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (reservoir, _) =>
        {
            await _engine.DeclareAsync($"reservoir {reservoir:N}", identifier: reservoir,
                properties: new Dictionary<string, object?> { ["description"] = description });
            await _engine.RelateAsync(reservoir, _references, shared);
        });
        return made;
    }

    private async Task<Guid> MemberAsync(string name, Guid kind)
    {
        var member = await _engine.DeclareAsync($"{name} {Guid.NewGuid():N}");
        await _engine.RelateAsync(member, _is, kind);
        return member;
    }
}
