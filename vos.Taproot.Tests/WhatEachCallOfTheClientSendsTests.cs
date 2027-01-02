using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Taproot.Tests;

[Collection(nameof(CliEnvVarCollection))]
public class WhatEachCallOfTheClientSendsTests
{
    private const string Id = "7f1c2a54-0b0e-4a55-9d57-3f0c8f3f6f10";
    private const string Named = "low%20level%2F%C3%A9";
    private static readonly Guid AnyId = Guid.Parse(Id);
    private const string AnyName = "low level/é";
    private static readonly DateTime From = new(2026, 5, 17, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime To = new(2026, 5, 18, 12, 0, 0, DateTimeKind.Utc);
    private const string FromSent = "2026-05-17T12%3A00%3A00.0000000Z";
    private const string ToSent = "2026-05-18T12%3A00%3A00.0000000Z";

    private static readonly Dictionary<string, Func<MyceliumClient, Task<JsonElement>>> CallsAnsweredWithWhatWasRead = new()
    {
        ["GET /api/logs/tail?lines=5&service=phloem"] = client => client.GetLogTailAsync(5, "phloem"),
        [$"GET /api/requests?limit=5&connection={Id}"] = client => client.GetLatestRequestsAsync(5, AnyId),
        ["GET /api/things"] = client => client.GetAllThingsAsync(),
        ["GET /api/properties/types"] = client => client.GetPropertyTypesAsync(),
        ["GET /api/things/properties?scope=own"] = client => client.GetAllPropertiesAsync("own"),
        [$"GET /api/things/{Id}/properties"] = client => client.GetPropertiesAsync(AnyId),
        [$"GET /api/things/{Id}/inherited-properties"] = client => client.GetInheritedPropertiesAsync(AnyId),
        ["""POST /api/snapshots {"ids":["a"]}"""] = client => client.ReadSelectionAsync(new JsonObject { ["ids"] = new JsonArray("a") }),
        ["""POST /api/things {"Name":"Spring1","IsArchetype":true}"""] = client => client.CreateThingAsync("Spring1", isArchetype: true),
        [$$"""PUT /api/things/{{Id}}/properties {"Name":"level","Type":"vos.Integer","Value":3}"""] = client => client.SetPropertyAsync(AnyId, "level", "int", 3),
        [$$"""POST /api/things/{{Id}}/properties {"Name":"level","Type":"vos.Integer","Value":3}"""] = client => client.AddPropertyAsync(AnyId, "level", "int", 3),
        ["GET /api/relationships"] = client => client.GetAllRelationshipsAsync(),
        [$"GET /api/relationships/{Id}/ranges"] = client => client.GetRelationshipRangesAsync(AnyId),
        [$"GET /api/relationships/{Id}/states"] = client => client.GetRelationshipStatesAsync(AnyId),
        [$$"""POST /api/relationships {"SubjectId":"{{Id}}","PredicateId":"{{Id}}","TargetId":"{{Id}}"}"""] =
            client => client.CreateRelationshipAsync(AnyId, AnyId, AnyId),
        ["GET /api/mycelium/services"] = client => client.GetAllServicesAsync(),
        ["GET /api/mycelium/connections"] = client => client.GetAllConnectionsAsync(),
        ["""POST /api/model/fragment {"Name":"a"}"""] = client => client.ApplyFragmentAsync("""{"Name":"a"}"""),
        [$$"""POST /api/model/promote {"RecordId":"{{Id}}","Reason":"kept","FollowedPredicateNames":["has"],"Template":"project.seed.json","ProjectName":"Willow Bend"}"""] =
            client => client.PromoteAsync(AnyId, "kept", ["has"], "project.seed.json", "Willow Bend"),
        [$$"""POST /api/model/prune {"RootThingId":"{{Id}}","FollowedPredicateNames":["has"]}"""] = client => client.PruneAsync(AnyId, ["has"]),
        ["GET /api/engines/metrics"] = client => client.GetEngineMetricsAsync(),
        ["GET /api/engines/metrics/reactors"] = client => client.GetEngineReactorsAsync(),
        ["GET /api/snapshots/resolution/metrics"] = client => client.GetSnapshotResolutionMetricsAsync(),
        ["GET /api/model/versions"] = client => client.GetPastValuesHeldAsync(),
        ["GET /api/mycelium/startup-status"] = client => client.GetSeedStatusAsync(),
        ["GET /api/mycelium/library-seeds"] = client => client.ListLibrarySeedsAsync(),
        [$"POST /api/mycelium/library-seeds/{Named}/load"] = client => client.LoadLibrarySeedAsync(AnyName),
        [$"PUT /api/mycelium/library-seeds/{Named}"] = client => client.SaveLibrarySeedAsync(AnyName),
        ["POST /api/mycelium/seeds/reload"] = client => client.ReloadSeedsAsync(),
        ["GET /api/endpoints"] = client => client.GetEndpointsAsync(),
        ["GET /api/models"] = client => client.ListModelsAsync(),
        [$$"""PUT /api/auth/users/{{Id}}/password {"CurrentPassword":"old","NewPassword":"new"}"""] = client => client.ChangePasswordAsync(AnyId, "old", "new"),
        ["""POST /api/auth/administration {"view":"accounts"}"""] = client => client.AdministerAccountsAsync(new { view = "accounts" }),
        ["GET /api/config/property-mode"] = client => client.GetDefaultPropertyModeAsync(),
        ["""PUT /api/config/property-mode {"Mode":"Ring","RingBufferSize":4,"FullHistorySecondsInMemory":9}"""] =
            client => client.SetDefaultPropertyModeAsync("Ring", ringBufferSize: 4, fullHistorySecondsInMemory: 9),
        [$"GET /api/things/{Id}/properties/{Named}/mode"] = client => client.GetPropertyModeAsync(AnyId, AnyName),
        [$$"""PUT /api/things/{{Id}}/properties/{{Named}}/mode {"Mode":"Sampled","SampleRate":2,"SampleSeconds":3}"""] =
            client => client.SetPropertyModeAsync(AnyId, AnyName, "Sampled", sampleRate: 2, sampleSeconds: 3),
        [$"GET /api/relationships/{Id}/properties/{Named}/mode"] = client => client.GetRelationshipPropertyModeAsync(AnyId, AnyName),
        [$$"""PUT /api/relationships/{{Id}}/properties/{{Named}}/mode {"Mode":"Ring","RingBufferSize":4}"""] =
            client => client.SetRelationshipPropertyModeAsync(AnyId, AnyName, "Ring", ringBufferSize: 4),
        ["GET /api/config/value-writers"] = client => client.GetValueWritersAsync(),
        [$$"""POST /api/model/prune {"RootThingId":"{{Id}}","FollowedPredicateNames":["has"],"Expected":["{{Id}}"]}"""] =
            client => client.PruneExactlyAsync(AnyId, ["has"], [AnyId]),
        [$"GET /api/model?timestamp={FromSent}"] = client => client.GetModelAtTimeAsync(From),
        [$"GET /api/things/{Id}/properties/{Named}/versions?startTime={FromSent}&endTime={ToSent}"] =
            client => client.GetPropertyVersionsAsync(AnyId, AnyName, From, To),
        [$"GET /api/things/{Id}/properties/{Named}/history?from={FromSent}&to={ToSent}&limit=5"] =
            client => client.GetPropertyHistoryAsync(AnyId, AnyName, From, To, limit: 5),
        [$"GET /api/relationships/{Id}/properties/{Named}/versions?startTime={FromSent}&endTime={ToSent}&limit=5"] =
            client => client.GetRelationshipPropertyVersionsAsync(AnyId, AnyName, From, To, limit: 5),
        ["""POST /api/temporal/reduce {"Property":"level"}"""] = client => client.ReduceHistoryAsync(new JsonObject { ["Property"] = "level" }),
        ["""POST /api/temporal/changes {"Limit":5}"""] = client => client.ListChangesAsync(new JsonObject { ["Limit"] = 5 }),
        ["GET /api/time"] = client => client.GetPlatformTimeAsync(),
        [$"GET /api/things/{Id}/mutations?startTime={FromSent}"] = client => client.GetThingMutationsAsync(AnyId, From),
        [$"GET /api/mutations?endTime={ToSent}"] = client => client.GetModelMutationsAsync(null, To),
        [$"GET /api/relationships/{Id}/mutations?startTime={FromSent}&endTime={ToSent}"] = client => client.GetRelationshipMutationsAsync(AnyId, From, To),
        [$$"""POST /api/things/{{Id}}/ranges {"Name":"low","Criteria":"level = 1","Property":"level"}"""] =
            client => client.CreateRangeAsync(AnyId, "low", "level = 1", "level"),
        [$"GET /api/things/{Id}/ranges"] = client => client.GetRangesAsync(AnyId),
        [$"GET /api/things/{Id}/states"] = client => client.GetStatesAsync(AnyId),
        [$"GET /api/things/{Id}/state-transitions?from={FromSent}&to={ToSent}"] = client => client.GetStateTransitionsAsync(AnyId, From, To),
        [$"GET /api/things/{Id}/states/{Named}/occurrences?from={FromSent}&to={ToSent}"] = client => client.GetStateOccurrencesAsync(AnyId, AnyName, From, To),
        [$"GET /api/things/{Id}/state-transitions?from={FromSent}&limit=5"] = client => client.GetStateTransitionsAsync(AnyId, From, null, 5),
        [$"GET /api/things/{Id}/states/{Named}/occurrences?to={ToSent}&limit=5"] =
            client => client.GetStateOccurrencesAsync(AnyId, AnyName, null, To, 5),
        ["""POST /api/ranges/validate {"Criteria":"level = 1"}"""] = client => client.ValidateCriteriaAsync("level = 1"),
        [$"GET /api/states/{Named}/things?type=Spring&includeArchetypes=true&limit=5"] =
            client => client.GetThingsInStateAsync(AnyName, new StateListNarrowing(Type: "Spring", IncludeArchetypes: true, Limit: 5)),
    };

    private static readonly Dictionary<string, Func<MyceliumClient, Task<JsonElement?>>> CallsAnsweredWithNothingWhenNotFound = new()
    {
        [$"GET /api/requests/{Id}"] = client => client.GetRequestAsync(AnyId),
        ["GET /api/model/declarations"] = client => client.GetModelDeclarationsAsync(),
        [$"GET /api/things/{Id}"] = client => client.GetThingAsync(AnyId),
        [$"GET /api/things?boundBy={Id}"] = client => client.GetThingBoundByAsync(AnyId),
        [$"GET /api/relationships/{Id}"] = client => client.GetRelationshipAsync(AnyId),
        [$"GET /api/things/{Id}?timestamp={FromSent}"] = client => client.GetThingAtTimeAsync(AnyId, From),
        [$"GET /api/things/{Id}?timestamp={FromSent}&retracted=true"] = client => client.GetThingAtTimeEvenIfDeletedSinceAsync(AnyId, From),
        [$"GET /api/things/{Id}/ranges/{Named}"] = client => client.GetRangeAsync(AnyId, AnyName),
    };

    private static readonly Dictionary<string, Func<MyceliumClient, Task>> OtherCalls = new()
    {
        [$"DELETE /api/things/{Id}"] = client => client.DeleteThingAsync(AnyId),
        [$$"""PUT /api/things/{{Id}}/name {"Name":"Spring2"}"""] = client => client.RenameThingAsync(AnyId, "Spring2"),
        [$"DELETE /api/things/{Id}/properties/{Named}"] = client => client.DeletePropertyAsync(AnyId, AnyName),
        [$"DELETE /api/relationships/{Id}"] = client => client.DeleteRelationshipAsync(AnyId),
        [$"DELETE /api/relationships/{Id}/properties/{Named}"] = client => client.DeleteRelationshipPropertyAsync(AnyId, AnyName),
        [$"DELETE /api/things/{Id}/ranges/{Named}"] = client => client.DeleteRangeAsync(AnyId, AnyName),
        [$"POST /api/mycelium/services/{Id}/stop"] = client => client.StopServiceAsync(AnyId),
        [$"POST /api/mycelium/services/{Id}/start"] = client => client.StartServiceAsync(AnyId),
        [$$"""POST /api/things/{{Id}}/properties/{{Named}}/facts {"Value":3}"""] = client => client.WriteFactAsync(AnyId, AnyName, 3),
        ["POST /api/mycelium/shutdown"] = client => client.ShutdownMyceliumAsync(),
        ["GET /api/model"] = client => client.GetModelJsonAsync(),
        ["""POST /api/model {"Name":"a"}"""] = client => client.SetModelAsync("""{"Name":"a"}"""),
        ["DELETE /api/model"] = client => client.ClearModelAsync(),
        [$$"""POST /api/endpoints/{{Named}} {"a":1}"""] = client => client.PostToEndpointAsync(AnyName, """{"a":1}"""),
    };

    public static TheoryData<string> Read() => Sent(CallsAnsweredWithWhatWasRead.Keys);
    public static TheoryData<string> ReadOrNothing() => Sent(CallsAnsweredWithNothingWhenNotFound.Keys);
    public static TheoryData<string> Others() => Sent(OtherCalls.Keys);

    [Theory]
    [MemberData(nameof(Read))]
    public async Task A_read_sends_this_request_and_answers_what_it_read(string expected)
    {
        var platform = new Platform(HttpStatusCode.OK);

        var answer = await CallsAnsweredWithWhatWasRead[expected](platform.Client);

        platform.Sent.Should().Equal(expected);
        answer.GetProperty("sequenceNumber").GetInt64().Should().Be(7);
    }

    [Theory]
    [MemberData(nameof(ReadOrNothing))]
    public async Task A_read_of_one_thing_sends_this_request_and_answers_nothing_only_when_it_is_not_found(string expected)
    {
        var holding = new Platform(HttpStatusCode.OK);
        var without = new Platform(HttpStatusCode.NotFound);

        var answer = await CallsAnsweredWithNothingWhenNotFound[expected](holding.Client);
        var missing = await CallsAnsweredWithNothingWhenNotFound[expected](without.Client);

        holding.Sent.Should().Equal(expected);
        answer!.Value.GetProperty("sequenceNumber").GetInt64().Should().Be(7);
        missing.Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(Others))]
    public async Task Any_other_call_sends_this_request(string expected)
    {
        var platform = new Platform(HttpStatusCode.OK);

        await OtherCalls[expected](platform.Client);

        platform.Sent.Should().Equal(expected);
    }

    private static TheoryData<string> Sent(IEnumerable<string> requests)
    {
        var data = new TheoryData<string>();
        foreach (var request in requests) data.Add(request);
        return data;
    }

    private sealed class Platform
    {
        public List<string> Sent { get; } = [];
        public MyceliumClient Client { get; }

        public Platform(HttpStatusCode status) =>
            Client = new MyceliumClient("https://localhost:7243", "an-api-key", new MockHttpMessageHandler(request =>
            {
                if (request.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenRoute.Granted("a-token");
                Sent.Add(Written(request));
                return new HttpResponseMessage(status)
                {
                    Content = new StringContent("""{"sequenceNumber":7}""", Encoding.UTF8, "application/json"),
                };
            }));

        private static string Written(HttpRequestMessage request)
        {
            var line = $"{request.Method} {request.RequestUri!.PathAndQuery}";
            if (request.Content is not { } content) return line;
            content.Headers.ContentType!.ToString().Should().Be("application/json; charset=utf-8");
            return $"{line} {content.ReadAsStringAsync().GetAwaiter().GetResult()}";
        }
    }
}
