using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Forage.Services;
using vos.Service.Forage.Tests.Helpers;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Forage.Tests.Services;

public class SitePlacesWriterTests
{
    private const string Site = "Willow Bend";
    private const string UnderRulesOf = "underRulesOf";

    private readonly ModelBuilder _model = new ModelBuilder()
        .Bound(LandIntakeRoles.PlaceNesting, "isIn")
        .Bound(LandIntakeRoles.RootPlace, "Earth")
        .Relate("Poland", "isIn", "Earth")
        .Relate(Site, "isIn", "Earth");

    private readonly List<(string[] Added, string[] Removed)> _writes = [];

    private ModelBuilder WithTheRoleBound() => _model.Bound(LandIntakeRoles.RulesBinding, UnderRulesOf);

    private readonly CapturingLogger<SitePlacesWriter> _log = new();

    private async Task RelateAsync(HttpStatusCode answer = HttpStatusCode.OK, Exception? theReadFailsWith = null)
    {
        var mycelium = new MockHttpMessageHandler(request =>
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == RelationshipWrite.Route) Record(request);
            return new HttpResponseMessage(answer) { Content = new StringContent("{}") };
        });
        var writer = new SitePlacesWriter(
            new OneSnapshot(_model.Build(), theReadFailsWith),
            new MyceliumRelationshipClient(
                new PerCallHttpClientFactory(mycelium), NullLogger<MyceliumRelationshipClient>.Instance,
                "http://localhost:7243", new LaunchToken("test-token")),
            _log);

        await writer.RelateAsync(_model.Id(Site), default);
    }

    private void Record(HttpRequestMessage request)
    {
        var names = _model.Build().Things.ToDictionary(thing => thing.Id, thing => thing.Name!);
        var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement;
        _writes.Add((Targets("relationships"), Targets("retractions")));

        string[] Targets(string list) => [.. body.GetProperty(list).EnumerateArray().Select(edge =>
        {
            edge.GetProperty("subject").GetGuid().Should().Be(_model.Id(Site));
            edge.GetProperty("predicate").GetGuid().Should().Be(_model.Id(UnderRulesOf));
            return names[edge.GetProperty("target").GetGuid()];
        }).Order()];
    }

    [Fact]
    public async Task A_site_is_related_to_its_place_and_to_each_place_containing_it_but_not_to_the_root()
    {
        WithTheRoleBound().Relate(Site, "isIn", "Mazovia").Relate("Mazovia", "isIn", "Poland");

        await RelateAsync();

        var write = _writes.Should().ContainSingle().Subject;
        write.Added.Should().Equal("Mazovia", "Poland");
        write.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task A_place_reached_by_two_ways_is_related_once()
    {
        WithTheRoleBound().Relate(Site, "isIn", "Mazovia").Relate("Mazovia", "isIn", "Poland").Relate(Site, "isIn", "Poland");

        await RelateAsync();

        _writes.Should().ContainSingle().Which.Added.Should().Equal("Mazovia", "Poland");
    }

    [Fact]
    public async Task Only_what_is_missing_is_written()
    {
        WithTheRoleBound().Relate(Site, "isIn", "Mazovia").Relate("Mazovia", "isIn", "Poland").Relate(Site, UnderRulesOf, "Poland");

        await RelateAsync();

        _writes.Should().ContainSingle().Which.Added.Should().Equal("Mazovia");
    }

    [Fact]
    public async Task Nothing_is_written_where_every_place_is_related_already()
    {
        WithTheRoleBound().Relate(Site, "isIn", "Poland").Relate(Site, UnderRulesOf, "Poland");

        await RelateAsync();

        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_place_that_no_longer_contains_the_site_is_taken_back_in_the_same_write()
    {
        WithTheRoleBound().Relate(Site, "isIn", "Poland").Relate(Site, UnderRulesOf, "Portugal");

        await RelateAsync();

        var write = _writes.Should().ContainSingle().Subject;
        write.Added.Should().Equal("Poland");
        write.Removed.Should().Equal("Portugal");
    }

    [Fact]
    public async Task A_site_under_the_root_alone_is_related_to_no_place()
    {
        WithTheRoleBound();

        await RelateAsync();

        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_model_that_binds_no_such_relationship_gets_nothing_written()
    {
        _model.Relate(Site, "isIn", "Poland");

        await RelateAsync();

        _writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task A_write_the_platform_refuses_for_good_is_logged_once_and_does_not_stop_the_step(HttpStatusCode answer)
    {
        WithTheRoleBound().Relate(Site, "isIn", "Poland");

        var relate = () => RelateAsync(answer);

        await relate.Should().NotThrowAsync();
        _writes.Should().ContainSingle();
        _log.ErrorLines.Should().ContainSingle();
    }

    [Fact]
    public async Task A_write_that_is_not_answered_fails_the_step_so_that_it_may_be_tried_again()
    {
        WithTheRoleBound().Relate(Site, "isIn", "Poland");

        var relate = () => RelateAsync(HttpStatusCode.ServiceUnavailable);

        await relate.Should().ThrowAsync<FailureCanBeTriedAgainException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_model_that_cannot_be_read_fails_the_step_so_that_it_may_be_tried_again(bool theReadTimesOut)
    {
        WithTheRoleBound().Relate(Site, "isIn", "Poland");

        var relate = () => RelateAsync(theReadFailsWith: theReadTimesOut ? new TaskCanceledException() : new HttpRequestException());

        await relate.Should().ThrowAsync<FailureCanBeTriedAgainException>();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_second_try_writes_only_what_is_still_missing()
    {
        WithTheRoleBound().Relate(Site, "isIn", "Mazovia").Relate("Mazovia", "isIn", "Poland");
        var firstTry = () => RelateAsync(HttpStatusCode.ServiceUnavailable);
        await firstTry.Should().ThrowAsync<FailureCanBeTriedAgainException>();
        _model.Relate(Site, UnderRulesOf, "Poland");

        await RelateAsync();

        _writes.Should().HaveCount(2);
        _writes[1].Added.Should().Equal("Mazovia");
    }

    private sealed class OneSnapshot(SnapshotDocument snapshot, Exception? theReadFailsWith) : ISubscriptionClient
    {
        public event Action? Reconnected { add { } remove { } }

        public Task<SnapshotReadResult> ReadSnapshotAsync(SubscriptionSelector selector, CancellationToken ct = default) =>
            theReadFailsWith is null
                ? Task.FromResult(new SnapshotReadResult(0, snapshot))
                : Task.FromException<SnapshotReadResult>(theReadFailsWith);

        public Task<SubscribeResult> SubscribeAsync(SubscriptionSelector selector, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UnsubscribeAsync(Guid subscriptionId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<AddObjectsResult> AddObjectsAsync(Guid subscriptionId, SubscriptionSelector selector, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task RemoveObjectsAsync(Guid subscriptionId, IEnumerable<Guid> objectIds, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<ModelChangeEvent> StreamAsync(Guid subscriptionId, long fromSequence, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
