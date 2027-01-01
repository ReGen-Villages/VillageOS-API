using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Taproot.Tests;

[Collection(nameof(CliEnvVarCollection))]
public class MyceliumClientTests
{
    private const string MyceliumUrl = "https://localhost:7243";
    private const string KeyPrefix = "vos_sk_0123456789";
    private const string ApiKey = KeyPrefix + "abcdefghijklmnopqrstuv";
    private const string ServiceToken = "test-jwt-from-mycelium";

    [Fact]
    public void Ctor_TrimsTrailingSlashFromMyceliumUrl()
    {
        var (client, _) = NewClient(_ => Ok(), myceliumUrl: "https://localhost:7243///");
        // The trimmed address is private, so this shows only that trailing slashes do not stop the client being built.
        client.Should().NotBeNull();
    }

    [Fact]
    public async Task Ctor_ExplicitApiKey_UsedDirectlyOnTokenRequest()
    {
        TokenRequest? sent = null;
        var (client, _) = NewClient(req =>
        {
            sent = TokenRoute.Read(req);
            return TokenResponse(ServiceToken);
        }, apiKey: "vos_sk_9876543210explicit");

        await client.GetTokenAsync();

        sent!.ClientId.Should().Be("vos_sk_9876543210");
        sent.Secret.Should().Be("vos_sk_9876543210explicit");
    }

    [Fact]
    public async Task Ctor_NullApiKey_IsRefusedWithoutReadingVosApiKey()
    {
        var original = Environment.GetEnvironmentVariable("VOS_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("VOS_API_KEY", "from-env");
            var (client, mycelium) = NewClient(_ => TokenResponse(ServiceToken), apiKey: null);

            var act = async () => await client.GetTokenAsync();

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*VOS_API_KEY*");
            mycelium.Requests.Should().BeEmpty();
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_API_KEY", original);
        }
    }

    [Fact]
    public async Task Ctor_NoApiKeyAnywhere_GetTokenThrowsNamingVosApiKeyFileNotAFlag()
    {
        var original = Environment.GetEnvironmentVariable("VOS_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("VOS_API_KEY", null);
            var (client, _) = NewClient(_ => Ok(), apiKey: null);

            var act = async () => await client.GetTokenAsync();

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*VOS_API_KEY_FILE*")
                .Where(thrown => !thrown.Message.Contains("--api"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_API_KEY", original);
        }
    }

    // ConsoleOptions treats a key file holding only whitespace as no key at all, so the client has to agree:
    // otherwise the command line sends the blank key and the operator gets a rejection from the server
    // instead of being told the file is empty.
    [Fact]
    public async Task Ctor_WhitespaceApiKey_GetTokenThrowsNamingVosApiKeyFile()
    {
        var (client, handler) = NewClient(_ => Ok(), apiKey: "   ");

        var act = async () => await client.GetTokenAsync();

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*VOS_API_KEY_FILE*");
        handler.Requests.Should().BeEmpty("a blank key must never reach the server");
    }

    [Fact]
    public async Task Ctor_PublicNoApiKeyOverload_IsRefusedWithoutReadingVosApiKey()
    {
        var original = Environment.GetEnvironmentVariable("VOS_API_KEY");
        using var broker = new TcpListener(IPAddress.Loopback, 0);
        broker.Start();
        try
        {
            Environment.SetEnvironmentVariable("VOS_API_KEY", "from-env");
            var client = new MyceliumClient($"http://127.0.0.1:{((IPEndPoint)broker.LocalEndpoint).Port}");

            var act = async () => await client.GetTokenAsync();

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*VOS_API_KEY*");
            broker.Pending().Should().BeFalse("a client given no key calls nothing");
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_API_KEY", original);
        }
    }

    [Fact]
    public async Task GetTokenAsync_PresentsTheKeyAsTheClientOfTheClientCredentialsGrantAndReturnsTheAccessToken()
    {
        TokenRequest? sent = null;
        var (client, handler) = NewClient(req =>
        {
            sent = TokenRoute.Read(req);
            return TokenResponse(ServiceToken);
        });

        var token = await client.GetTokenAsync();

        token.Should().Be(ServiceToken);
        handler.Requests.Should().ContainSingle();
        sent!.Method.Should().Be(HttpMethod.Post);
        handler.Requests.Single().RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}{TokenRoute.Path}");
        sent.MediaType.Should().Be("application/x-www-form-urlencoded");
        sent.ClientId.Should().Be(KeyPrefix);
        sent.Secret.Should().Be(ApiKey);
        sent.Fields.Should().Equal(new Dictionary<string, string> { ["grant_type"] = TokenRoute.ClientCredentialsGrant });
    }

    [Fact]
    public async Task GetTokenAsync_ForAModel_NamesTheModelInTheModelField()
    {
        var model = Guid.Parse("7a1f0f5e-52a4-4c7b-9d0a-3f1f3c1f8a10");
        TokenRequest? sent = null;
        var (client, _) = NewClient(req =>
        {
            sent = TokenRoute.Read(req);
            return TokenResponse(ServiceToken);
        });

        await client.ForModel(model).GetTokenAsync();

        sent!.Fields.Should().Equal(new Dictionary<string, string>
        {
            ["grant_type"] = TokenRoute.ClientCredentialsGrant,
            ["model"] = model.ToString(),
        });
    }

    [Fact]
    public async Task GetTokenAsync_Refused_ShowsThePlatformsDescriptionOfTheRefusal()
    {
        var (client, _) = NewClient(_ => TokenRoute.Refused(HttpStatusCode.Unauthorized, "invalid_client", "The key is not known."));

        var act = async () => await client.GetTokenAsync();

        (await act.Should().ThrowExactlyAsync<KeyRefusedException>())
            .Which.Message.Should().Be("API key authentication failed (Unauthorized): The key is not known.");
    }

    [Fact]
    public async Task GetTokenAsync_CachesToken_NoSecondHttpCallWithinExpiry()
    {
        var (client, handler) = NewClient(_ => TokenResponse(ServiceToken));

        var first = await client.GetTokenAsync();
        var second = await client.GetTokenAsync();

        first.Should().Be(second);
        handler.Requests.Should().ContainSingle("second call should hit the cache");
    }

    [Fact]
    public async Task GetTokenAsync_ExpiredToken_RefetchesViaClockInjection()
    {
        var now = new DateTime(2026, 5, 17, 12, 0, 0, DateTimeKind.Utc);
        var (client, handler) = NewClient(_ => TokenResponse(ServiceToken), clock: () => now);

        await client.GetTokenAsync();
        handler.Requests.Should().ContainSingle();

        now = now.AddMinutes(5);
        await client.GetTokenAsync();

        handler.Requests.Should().HaveCount(2, "expired cache should trigger a fresh fetch");
    }

    [Theory]
    [InlineData(300)]
    [InlineData(600)]
    [InlineData(3600)]
    public async Task GetTokenAsync_HoldsTheTokenForTheLifetimeTheAnswerStates_LessAMinute(int expiresInSeconds)
    {
        var start = new DateTime(2026, 5, 17, 12, 0, 0, DateTimeKind.Utc);
        var now = start;
        var (client, handler) = NewClient(_ => TokenRoute.Granted(ServiceToken, expiresInSeconds), clock: () => now);

        await client.GetTokenAsync();
        now = start.AddSeconds(expiresInSeconds - 61);
        await client.GetTokenAsync();
        handler.Requests.Should().ContainSingle("the token is held until a minute before the lifetime the answer states");

        now = start.AddSeconds(expiresInSeconds - 60);
        await client.GetTokenAsync();
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetTokenAsync_AnAnswerStatingNoLifetime_IsNotHeld()
    {
        var (client, handler) = NewClient(_ => TokenRoute.GrantedStatingNoLifetime(ServiceToken));

        (await client.GetTokenAsync()).Should().Be(ServiceToken);
        await client.GetTokenAsync();

        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetTokenAsync_NonSuccessResponse_ThrowsWithBodyInMessage()
    {
        var (client, _) = NewClient(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("API key invalid")
        });

        var act = async () => await client.GetTokenAsync();

        var ex = (await act.Should().ThrowAsync<InvalidOperationException>()).Which;
        ex.Message.Should().Contain("API key invalid");
        ex.Message.Should().Contain("Unauthorized");
    }

    [Fact]
    public async Task AuthenticatedCall_SetsBearerHeaderFromToken()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path)
                return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("[]");
        });

        await client.GetAllThingsAsync();

        captured!.Headers.Authorization.Should().NotBeNull();
        captured.Headers.Authorization!.Scheme.Should().Be("Bearer");
        captured.Headers.Authorization.Parameter.Should().Be(ServiceToken);
    }

    [Fact]
    public async Task GetAllThingsAsync_ParsesJsonArray()
    {
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Get);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/things");
            return JsonResponse("[{\"Id\":\"00000000-0000-0000-0000-000000000001\",\"Name\":\"alice\"}]");
        });

        var result = await client.GetAllThingsAsync();

        result.ValueKind.Should().Be(JsonValueKind.Array);
        result.GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task GetAllConnectionsAsync_ReadsBackWhatThePlatformAnswers()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : JsonResponse("""[{"ServiceName":"Xylem","Connected":true}]"""));

        var connections = await client.GetAllConnectionsAsync();

        connections.GetArrayLength().Should().Be(1);
        connections[0].GetProperty("ServiceName").GetString().Should().Be("Xylem");
    }

    [Fact]
    public async Task GetAllRelationshipsAsync_RoutesToRelationshipsEndpoint()
    {
        await VerifyGetEndpointHit("/api/relationships", c => c.GetAllRelationshipsAsync());
    }

    [Fact]
    public async Task GetAllServicesAsync_RoutesToMyceliumServicesEndpoint()
    {
        await VerifyGetEndpointHit("/api/mycelium/services", c => c.GetAllServicesAsync());
    }

    [Fact]
    public async Task GetSeedStatusAsync_RoutesToStartupStatusEndpoint()
    {
        await VerifyGetEndpointHit("/api/mycelium/startup-status", c => c.GetSeedStatusAsync());
    }

    [Fact]
    public async Task ListLibrarySeedsAsync_RoutesToLibrarySeedsEndpoint()
    {
        await VerifyGetEndpointHit("/api/mycelium/library-seeds", c => c.ListLibrarySeedsAsync());
    }

    [Fact]
    public async Task GetEndpointsAsync_RoutesToEndpointsEndpoint()
    {
        await VerifyGetEndpointHit("/api/endpoints", c => c.GetEndpointsAsync());
    }

    [Fact]
    public async Task ListModelsAsync_RoutesToModelsEndpoint()
    {
        await VerifyGetEndpointHit("/api/models", c => c.ListModelsAsync());
    }

    [Fact]
    public async Task GetLogTailAsync_RoutesToLogsTailWithTheLinesAndServiceAsked()
    {
        var captured = await CaptureRequest(c => c.GetLogTailAsync(50, "irrigator"));

        captured.Method.Should().Be(HttpMethod.Get);
        captured.RequestUri!.PathAndQuery.Should().Be("/api/logs/tail?lines=50&service=irrigator");
    }

    [Fact]
    public async Task GetLogTailAsync_WithNothingAsked_SendsNoQuery()
    {
        var captured = await CaptureRequest(c => c.GetLogTailAsync(null, null));

        captured.RequestUri!.PathAndQuery.Should().Be("/api/logs/tail");
    }

    [Fact]
    public async Task DownloadLogAsync_RoutesToLogsDownloadAndKeepsThePlatformsFileName()
    {
        var (client, handler) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("line\n") };
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "\"watch-irrigator.log\"" };
            return response;
        });

        var download = await client.DownloadLogAsync("irrigator");

        handler.Requests.Last().RequestUri!.PathAndQuery.Should().Be("/api/logs/download?service=irrigator");
        download.FileName.Should().Be("watch-irrigator.log");
        (await new StreamReader(download.Content).ReadToEndAsync()).Should().Be("line\n");
    }

    [Fact]
    public async Task DownloadLogAsync_WithNoFileNameFromThePlatform_NamesTheFileAfterWhatWasAsked()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") });

        (await client.DownloadLogAsync(null)).FileName.Should().Be("mycelium.log");
        (await client.DownloadLogAsync("irrigator")).FileName.Should().Be("irrigator.log");
    }

    [Fact]
    public async Task FollowLogAsync_RoutesToLogsStreamWithABearerTokenAndYieldsEachEvent()
    {
        var (client, handler) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(": stream open\n\nevent: log\ndata: \"one\"\n\nevent: log\ndata: \"two\"\n\n")
            });

        var received = new List<ServerSentEvent>();
        await foreach (var one in client.FollowLogAsync(20, "irrigator", CancellationToken.None))
            received.Add(one);

        var request = handler.Requests.Last();
        request.RequestUri!.PathAndQuery.Should().Be("/api/logs/stream?tail=20&service=irrigator");
        request.Headers.Authorization!.Parameter.Should().Be(ServiceToken);
        received.Should().Equal(new ServerSentEvent("log", "\"one\""), new ServerSentEvent("log", "\"two\""));
    }

    [Fact]
    public async Task GetLatestRequestsAsync_RoutesToRequestsWithTheLimitAndConnectionAsked()
    {
        var connection = Guid.NewGuid();

        var narrowed = await CaptureRequest(c => c.GetLatestRequestsAsync(2, connection));
        var everything = await CaptureRequest(c => c.GetLatestRequestsAsync(null, null));

        narrowed.Method.Should().Be(HttpMethod.Get);
        narrowed.RequestUri!.PathAndQuery.Should().Be($"/api/requests?limit=2&connection={connection}");
        everything.RequestUri!.PathAndQuery.Should().Be("/api/requests");
    }

    [Fact]
    public async Task GetRequestAsync_ReturnsTheEntryAndNullWhereNoneIsShown()
    {
        var id = Guid.NewGuid();
        var (client, handler) = NewClient(req => req.RequestUri!.AbsolutePath switch
        {
            TokenRoute.Path => TokenResponse(ServiceToken),
            var path when path == $"/api/requests/{id}" => JsonResponse($"{{\"Id\":\"{id}\"}}"),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        var found = await client.GetRequestAsync(id);
        var missing = await client.GetRequestAsync(Guid.NewGuid());

        found!.Value.GetProperty("Id").GetGuid().Should().Be(id);
        missing.Should().BeNull();
    }

    [Fact]
    public async Task GetRequestAsync_OfAnEntryPastTheRetentionPeriod_ThrowsCarryingGone()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.Gone));

        var asking = () => client.GetRequestAsync(Guid.NewGuid());

        (await asking.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(HttpStatusCode.Gone);
    }

    [Fact]
    public async Task DownloadRequestsAsync_RoutesToTheHoursDownloadAndKeepsThePlatformsFileName()
    {
        var (client, handler) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}\n") };
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "\"requests-2026100311.jsonl\"" };
            return response;
        });

        var download = await client.DownloadRequestsAsync("2026100311");

        handler.Requests.Last().RequestUri!.PathAndQuery.Should().Be("/api/requests/download?hour=2026100311");
        download!.Value.FileName.Should().Be("requests-2026100311.jsonl");
        (await new StreamReader(download.Value.Content).ReadToEndAsync()).Should().Be("{}\n");
    }

    [Fact]
    public async Task DownloadRequestsAsync_WithNoFileNameFromThePlatform_NamesTheFileAfterTheHourAsked()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") });

        (await client.DownloadRequestsAsync("2026100311"))!.Value.FileName.Should().Be("requests-2026100311.jsonl");
        (await client.DownloadRequestsAsync(null))!.Value.FileName.Should().Be("requests-this-hour.jsonl");
    }

    [Fact]
    public async Task DownloadRequestsAsync_OfAnHourWithNoFile_ReturnsNull()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        (await client.DownloadRequestsAsync(null)).Should().BeNull();
    }

    [Fact]
    public async Task FollowRequestsAsync_RoutesToRequestsStreamWithTheConnectionAsked()
    {
        var connection = Guid.NewGuid();
        var (client, handler) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("event: request\ndata: {}\n\n") });

        var received = new List<ServerSentEvent>();
        await foreach (var one in client.FollowRequestsAsync(connection, CancellationToken.None))
            received.Add(one);

        handler.Requests.Last().RequestUri!.PathAndQuery.Should().Be($"/api/requests/stream?connection={connection}");
        received.Should().Equal(new ServerSentEvent("request", "{}"));
    }

    [Fact]
    public async Task WatchEventsAsync_RoutesToEventsStreamWithABearerTokenAndYieldsEachEvent()
    {
        var (client, handler) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(": stream open\n\nevent: ThingCreated\ndata: {\"Id\":\"a\"}\n\n")
            });

        var received = new List<ServerSentEvent>();
        await foreach (var one in client.WatchEventsAsync(CancellationToken.None))
            received.Add(one);

        var request = handler.Requests.Last();
        request.RequestUri!.PathAndQuery.Should().Be("/api/events/stream");
        request.Headers.Authorization!.Parameter.Should().Be(ServiceToken);
        received.Should().ContainSingle().Which.Should().Be(new ServerSentEvent("ThingCreated", "{\"Id\":\"a\"}"));
    }

    [Fact]
    public async Task PostToEndpointAsync_PostsTheBodyAsGivenToTheSubdomainRouteAndAnswersTheText()
    {
        HttpRequestMessage? captured = null;
        string? sent = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            sent = req.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"said\":1}") };
        });

        var answer = await client.PostToEndpointAsync("echo", "{\"say\": 1}");

        captured!.Method.Should().Be(HttpMethod.Post);
        captured.RequestUri!.AbsolutePath.Should().Be("/api/endpoints/echo");
        captured.Content!.Headers.ContentType!.MediaType.Should().Be("application/json");
        sent.Should().Be("{\"say\": 1}");
        answer.Should().Be("{\"said\":1}");
    }

    [Fact]
    public async Task RequestServiceAsync_PostsToTheHandlersRequestRoute()
    {
        var handlerId = Guid.NewGuid();
        var captured = await CaptureRequest(c => c.RequestServiceAsync(handlerId, "{}"));

        captured.Method.Should().Be(HttpMethod.Post);
        captured.RequestUri!.AbsolutePath.Should().Be($"/api/mycelium/services/{handlerId}/request");
    }

    [Fact]
    public async Task RetryCallAsync_PostsTheReasonToTheRecordsRetryRouteAndAnswersTheText()
    {
        var recordId = Guid.NewGuid();
        HttpRequestMessage? captured = null;
        string? sent = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            sent = req.Content!.ReadAsStringAsync().Result;
            return JsonResponse("{\"state\":\"Pending\"}");
        });

        var answer = await client.RetryCallAsync(recordId, "the rainfall reading is back");

        captured!.Method.Should().Be(HttpMethod.Post);
        captured.RequestUri!.AbsolutePath.Should().Be($"/api/relationships/{recordId}/retry");
        sent.Should().Be("{\"reason\":\"the rainfall reading is back\"}");
        answer.Should().Be("{\"state\":\"Pending\"}");
    }

    [Fact]
    public async Task RetryCallAsync_WithoutAReason_SendsAnEmptyBody()
    {
        string? sent = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            sent = req.Content!.ReadAsStringAsync().Result;
            return JsonResponse("{\"state\":\"Pending\"}");
        });

        await client.RetryCallAsync(Guid.NewGuid(), null);

        sent.Should().Be("{}");
    }

    [Fact]
    public async Task RetryCallAsync_OnRefusal_ThrowsCarryingTheStatusAndTheBrokersWords()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent("{\"error\":\"the record is Sent\"}") });

        var act = async () => await client.RetryCallAsync(Guid.NewGuid(), null);

        (await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*the record is Sent*"))
            .Which.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PostToEndpointAsync_OnRefusal_ThrowsCarryingTheRoutesWords()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{\"error\":\"No endpoint service registered for subdomain 'ghost'\"}")
            });

        var act = async () => await client.PostToEndpointAsync("ghost", "{}");

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*registered for subdomain 'ghost'*");
    }

    [Fact]
    public async Task GetDefaultPropertyModeAsync_RoutesToConfigPropertyModeEndpoint()
    {
        await VerifyGetEndpointHit("/api/config/property-mode", c => c.GetDefaultPropertyModeAsync());
    }

    [Fact]
    public async Task GetPropertyModeAsync_RoutesToPerPropertyModeEndpoint()
    {
        var thingId = Guid.NewGuid();
        await VerifyGetEndpointHit($"/api/things/{thingId}/properties/temp/mode",
            c => c.GetPropertyModeAsync(thingId, "temp"));
    }

    [Fact]
    public async Task GetRangesAsync_RoutesToThingRangesEndpoint()
    {
        var thingId = Guid.NewGuid();
        await VerifyGetEndpointHit($"/api/things/{thingId}/ranges", c => c.GetRangesAsync(thingId));
    }

    [Fact]
    public async Task GetStatesAsync_RoutesToThingStatesEndpoint()
    {
        var thingId = Guid.NewGuid();
        await VerifyGetEndpointHit($"/api/things/{thingId}/states", c => c.GetStatesAsync(thingId));
    }

    [Fact]
    public async Task GetRelationshipRangesAsync_RoutesToTheRelationshipRangesEndpoint()
    {
        var relationshipId = Guid.NewGuid();
        await VerifyGetEndpointHit($"/api/relationships/{relationshipId}/ranges", c => c.GetRelationshipRangesAsync(relationshipId));
    }

    [Fact]
    public async Task GetRelationshipStatesAsync_RoutesToTheRelationshipStatesEndpoint()
    {
        var relationshipId = Guid.NewGuid();
        await VerifyGetEndpointHit($"/api/relationships/{relationshipId}/states", c => c.GetRelationshipStatesAsync(relationshipId));
    }

    [Fact]
    public async Task GetRelationshipStatesAsync_OnRefusal_ThrowsCarryingThePlatformsReason()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("{\"error\":\"Reactive range evaluation is not active for this model.\"}")
            });

        var act = async () => await client.GetRelationshipStatesAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*not active for this model*");
    }

    [Fact]
    public async Task GetStateTransitionsAsync_RoutesToStateTransitionsWithTheWindow()
    {
        var thingId = Guid.NewGuid();
        var from = new DateTime(2026, 9, 20, 8, 0, 0, DateTimeKind.Utc);

        var request = await CaptureRequest(c => c.GetStateTransitionsAsync(thingId, from, null));

        request.RequestUri!.AbsolutePath.Should().Be($"/api/things/{thingId}/state-transitions");
        request.RequestUri.Query.Should().Be("?from=2026-09-20T08%3A00%3A00.0000000Z");
    }

    [Fact]
    public async Task GetStateOccurrencesAsync_RoutesToTheStatesOccurrencesWithTheWindow()
    {
        var thingId = Guid.NewGuid();
        var to = new DateTime(2026, 9, 20, 12, 0, 0, DateTimeKind.Utc);

        var request = await CaptureRequest(c => c.GetStateOccurrencesAsync(thingId, "too hot", null, to));

        request.RequestUri!.AbsolutePath.Should().Be($"/api/things/{thingId}/states/too%20hot/occurrences");
        request.RequestUri.Query.Should().Be("?to=2026-09-20T12%3A00%3A00.0000000Z");
    }

    [Fact]
    public async Task GetThingsInStateAsync_RoutesToStatesEndpointWithEscapedName()
    {
        await VerifyGetEndpointHit("/api/states/warm/things", c => c.GetThingsInStateAsync("warm"));
    }

    [Fact]
    public async Task GetThingsInStateAsync_NarrowedNowhereAsksForNothing()
    {
        var request = await CaptureRequest(c => c.GetThingsInStateAsync("warm"));

        request.RequestUri!.Query.Should().BeEmpty();
    }

    [Fact]
    public async Task GetThingsAsync_CarriesEveryNarrowingOnTheQueryString()
    {
        var container = Guid.NewGuid();

        var request = await CaptureRequest(c => c.GetThingsAsync(
            new ThingListNarrowing(Type: "Home", Within: container, Limit: 5, Properties: "area,storeys", Names: "Home-1,Home-2")));

        request.RequestUri!.AbsolutePath.Should().Be("/api/things");
        request.RequestUri.Query.Should()
            .Contain("name=Home-1%2CHome-2")
            .And.Contain("type=Home")
            .And.Contain($"within={container}")
            .And.Contain("limit=5")
            .And.Contain("properties=area%2Cstoreys");
    }

    [Fact]
    public async Task GetThingsAsync_OneNameAnsweredAsAThing_IsAListOfOne()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : JsonResponse("{\"Id\":\"a\",\"Name\":\"Home-1\"}"));

        var answer = await client.GetThingsAsync(new ThingListNarrowing(Names: "Home-1"));

        answer.ValueKind.Should().Be(JsonValueKind.Array);
        answer.GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task GetThingsAsync_OneNameAnsweredNotFound_IsAnEmptyList()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        var answer = await client.GetThingsAsync(new ThingListNarrowing(Names: "Nobody"));

        answer.ValueKind.Should().Be(JsonValueKind.Array);
        answer.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task GetThingsAsync_SeveralNamesAnsweredNotFound_IsAnEmptyList()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        var answer = await client.GetThingsAsync(new ThingListNarrowing(Names: "Nobody,Nothing"));

        answer.ValueKind.Should().Be(JsonValueKind.Array);
        answer.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task GetThingsAsync_AKindAnsweredNotFound_ThrowsCarryingThePlatformsReason()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{\"error\":\"This model holds no kind named \\\"Sprnig\\\"\"}")
            });

        var act = async () => await client.GetThingsAsync(new ThingListNarrowing(Type: "Sprnig"));

        (await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*no kind named*Sprnig*"))
            .Which.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetThingsAsync_OnRefusal_ThrowsCarryingThePlatformsReason()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"error\":\"No predicate is marked as writing containment.\"}")
            });

        var act = async () => await client.GetThingsAsync(new ThingListNarrowing(Within: Guid.NewGuid()));

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*writing containment*");
    }

    [Fact]
    public async Task GetThingsInStateAsync_CarriesEveryNarrowingOnTheQueryString()
    {
        var container = Guid.NewGuid();

        var request = await CaptureRequest(c => c.GetThingsInStateAsync(
            "empty",
            new StateListNarrowing(
                AlsoIn: "reachable",
                NotIn: "on_hold",
                Type: "Vessel",
                Within: container,
                IncludeArchetypes: true,
                Limit: 5,
                Properties: "capacity,fill",
                CountOnly: true)));

        request.RequestUri!.Query.Should()
            .Contain("alsoIn=reachable")
            .And.Contain("notIn=on_hold")
            .And.Contain("type=Vessel")
            .And.Contain($"within={container}")
            .And.Contain("countOnly=true")
            .And.Contain("includeArchetypes=true")
            .And.Contain("limit=5")
            .And.Contain("properties=capacity%2Cfill");
    }

    [Fact]
    public async Task GetThingAsync_FoundReturnsElement_NotFoundReturnsNull()
    {
        var id = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            return req.RequestUri.AbsolutePath == $"/api/things/{id}"
                ? JsonResponse($"{{\"Id\":\"{id}\"}}")
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        (await client.GetThingAsync(id)).Should().NotBeNull();

        var (client2, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        (await client2.GetThingAsync(id)).Should().BeNull();
    }

    [Fact]
    public async Task GetThingBoundByAsync_AsksForTheThingTheRoleBinds()
    {
        var role = Guid.NewGuid();

        var captured = await CaptureRequest(client => client.GetThingBoundByAsync(role));

        captured.Method.Should().Be(HttpMethod.Get);
        captured.RequestUri!.PathAndQuery.Should().Be($"/api/things?boundBy={role}");
    }

    [Fact]
    public async Task GetThingBoundByAsync_BoundReturnsTheThing_UnboundReturnsNull()
    {
        var role = Guid.NewGuid();
        var (bound, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path ? TokenResponse(ServiceToken) : JsonResponse("{\"Name\":\"Spring\"}"));
        var (unbound, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path ? TokenResponse(ServiceToken) : new HttpResponseMessage(HttpStatusCode.NotFound));

        (await bound.GetThingBoundByAsync(role))!.Value.GetProperty("Name").GetString().Should().Be("Spring");
        (await unbound.GetThingBoundByAsync(role)).Should().BeNull();
    }

    [Fact]
    public async Task AClientGivenAProgramName_NamesThatProgramOnEveryRequest()
    {
        HttpRequestMessage? captured = null;
        var client = new MyceliumClient(
            "https://localhost:7243", "an-api-key",
            new MockHttpMessageHandler(req =>
            {
                captured = req;
                return TokenResponse(ServiceToken);
            }),
            programName: "Another program");

        await client.GetTokenAsync();

        captured!.Headers.GetValues(MyceliumClient.ProgramHeader).Should().ContainSingle("Another program");
    }

    [Fact]
    public async Task GetRelationshipAsync_NotFound_ReturnsNull()
    {
        var (client, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path
                ? TokenResponse(ServiceToken)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        (await client.GetRelationshipAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task GetThingAtTimeAsync_WithTimestamp_AppendsTimestampQuery()
    {
        var id = Guid.NewGuid();
        var ts = new DateTime(2026, 5, 17, 12, 0, 0, DateTimeKind.Utc);
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse($"{{\"Id\":\"{id}\"}}");
        });

        await client.GetThingAtTimeAsync(id, ts);

        captured!.RequestUri!.Query.Should().StartWith("?timestamp=");
    }

    [Fact]
    public async Task GetThingAtTimeAsync_NoTimestamp_NoQueryString()
    {
        var id = Guid.NewGuid();
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse($"{{\"Id\":\"{id}\"}}");
        });

        await client.GetThingAtTimeAsync(id, null);

        captured!.RequestUri!.Query.Should().BeEmpty();
    }

    [Fact]
    public async Task GetThingAtTimeAsync_NotFound_ReturnsNull()
    {
        var (client, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path
                ? TokenResponse(ServiceToken)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        (await client.GetThingAtTimeAsync(Guid.NewGuid(), null)).Should().BeNull();
    }

    [Fact]
    public async Task GetRangeAsync_NotFound_ReturnsNull()
    {
        var (client, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path
                ? TokenResponse(ServiceToken)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        (await client.GetRangeAsync(Guid.NewGuid(), "warm")).Should().BeNull();
    }

    [Fact]
    public async Task GetRangeAsync_Found_ReturnsElement()
    {
        var thingId = Guid.NewGuid();
        var (client, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path
                ? TokenResponse(ServiceToken)
                : JsonResponse("{\"Name\":\"warm\"}"));

        var result = await client.GetRangeAsync(thingId, "warm");
        result.Should().NotBeNull();
    }

    [Fact]
    public async Task GetModelJsonAsync_ReturnsRawString()
    {
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"raw\":\"model\"}", Encoding.UTF8, "application/json")
            };
        });

        var json = await client.GetModelJsonAsync();

        json.Should().Be("{\"raw\":\"model\"}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateThingAsync_PostsTheNameAndWhetherItIsADeclaredType(bool isArchetype)
    {
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/things");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{\"Id\":\"...\"}");
        });

        await client.CreateThingAsync("Reservoir", isArchetype);

        capturedBody!.Value.GetProperty("Name").GetString().Should().Be("Reservoir");
        capturedBody!.Value.GetProperty("IsArchetype").GetBoolean().Should().Be(isArchetype);
    }

    [Fact]
    public async Task CreateRelationshipAsync_PostsTripleInBody()
    {
        var s = Guid.NewGuid(); var p = Guid.NewGuid(); var t = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/relationships");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.CreateRelationshipAsync(s, p, t);

        capturedBody!.Value.GetProperty("SubjectId").GetString().Should().Be(s.ToString());
        capturedBody.Value.GetProperty("PredicateId").GetString().Should().Be(p.ToString());
        capturedBody.Value.GetProperty("TargetId").GetString().Should().Be(t.ToString());
    }

    [Fact]
    public async Task ValidateCriteriaAsync_PostsCriteriaPayload()
    {
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/ranges/validate");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{\"isValid\":true}");
        });

        await client.ValidateCriteriaAsync("temp > 50");

        capturedBody!.Value.GetProperty("Criteria").GetString().Should().Be("temp > 50");
    }

    [Fact]
    public async Task ShowGroupAsync_AsksForAPreview_AndAnswersTheGroup()
    {
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/model/prune");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{\"group\":[{\"name\":\"Spring 1\"}]}");
        });

        var group = await client.ShowGroupAsync(Guid.NewGuid(), ["contains"]);

        capturedBody!.Value.GetProperty("Preview").GetBoolean().Should().BeTrue();
        group[0].GetProperty("name").GetString().Should().Be("Spring 1");
    }

    [Fact]
    public async Task ShowGroupAsync_SaysTheGroupMayBeGone_WhenTheAnswerIsNotAPreview()
    {
        var (client, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path ? TokenResponse(ServiceToken) : JsonResponse("{\"removed\":[]}"));

        var show = () => client.ShowGroupAsync(Guid.NewGuid(), ["contains"]);

        (await show.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().Contain("may have been removed");
    }

    [Fact]
    public async Task JudgeCriteriaAsync_PostsTheConditionsInTheOrderGiven()
    {
        var thingId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/things/{thingId}/criteria/verdicts");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{\"verdicts\":[\"holds\",\"doesNotHold\"]}");
        });

        await client.JudgeCriteriaAsync(thingId, ["temp > 50", "temp > 40"]);

        capturedBody!.Value.GetProperty("Texts").EnumerateArray().Select(text => text.GetString()).Should().Equal("temp > 50", "temp > 40");
    }

    [Fact]
    public async Task CreateRelationshipRangeAsync_PostsTheNameAndTheCondition()
    {
        var relationshipId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/relationships/{relationshipId}/ranges");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.CreateRelationshipRangeAsync(relationshipId, "Shared", "share < 1");

        capturedBody!.Value.GetProperty("Name").GetString().Should().Be("Shared");
        capturedBody!.Value.GetProperty("Criteria").GetString().Should().Be("share < 1");
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.NotFound, false)]
    public async Task DeleteRelationshipRangeAsync_SaysWhetherTheRangeWasThere(HttpStatusCode answered, bool wasThere)
    {
        var relationshipId = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Delete);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/relationships/{relationshipId}/ranges/Low%20flow");
            return new HttpResponseMessage(answered);
        });

        (await client.DeleteRelationshipRangeAsync(relationshipId, "Low flow")).Should().Be(wasThere);
    }

    [Fact]
    public async Task CreateRangeAsync_OmitsOptionalPropertyAndBoundsWhenNull()
    {
        var thingId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.CreateRangeAsync(thingId, "warm", "temp > 50");

        var body = capturedBody!.Value;
        body.GetProperty("Name").GetString().Should().Be("warm");
        body.GetProperty("Criteria").GetString().Should().Be("temp > 50");
        body.TryGetProperty("Property", out _).Should().BeFalse();
        body.TryGetProperty("Bounds", out _).Should().BeFalse();
    }

    [Fact]
    public async Task CreateRangeAsync_IncludesOptionalPropertyAndBoundsWhenSupplied()
    {
        var thingId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.CreateRangeAsync(thingId, "warm", "temp > 50", property: "temp", bounds: new { Min = 0, Max = 100 });

        var body = capturedBody!.Value;
        body.GetProperty("Property").GetString().Should().Be("temp");
        body.GetProperty("Bounds").GetProperty("Min").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task SwitchModelAsync_AgainstTheBrokersAnswerToAKeysToken_EntersTheNewModel()
    {
        var modelId = Guid.Parse("4c2e9b71-0d3a-4f6e-8a15-6b7d2e9f0c34");
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath switch
        {
            TokenRoute.Path => TokenRoute.Read(req).Fields.TryGetValue("model", out var model)
                ? TokenResponse($"key-token-for-{model}")
                : TokenResponse(ServiceToken),
            SwitchModelRoute => TheBrokersAnswerToAKeysSwitch(),
            _ => JsonResponse("[]"),
        });

        await client.GetTokenAsync();
        await client.SwitchModelAsync(modelId);

        (await client.GetTokenAsync()).Should().Be($"key-token-for-{modelId}");
    }

    [Fact]
    public async Task SwitchModelAsync_AsksTheTokenRouteForTheNewModel_AndNeverTheSwitchModelRoute()
    {
        var modelId = Guid.Parse("9b0e5a37-6c21-4d8f-b4a2-1e7f3c5d9a60");
        var modelsAsked = new List<string?>();
        var (client, handler) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == SwitchModelRoute) return TheBrokersAnswerToAKeysSwitch();
            if (req.RequestUri!.AbsolutePath != TokenRoute.Path) return JsonResponse("[]");
            modelsAsked.Add(TokenRoute.Read(req).Fields.GetValueOrDefault("model"));
            return TokenResponse(ServiceToken);
        });

        await client.GetTokenAsync();
        await client.SwitchModelAsync(modelId);

        modelsAsked.Should().Equal(null, modelId.ToString());
        handler.Requests.Should().NotContain(request => request.RequestUri!.AbsolutePath == SwitchModelRoute);
    }

    [Fact]
    public async Task SwitchModelAsync_HoldsTheNewModelsTokenUntilAMinuteBeforeTheLifetimeItsAnswerStates()
    {
        const int lifetime = 600;
        var modelId = Guid.Parse("1d6f8c42-a3b9-4e70-9c15-8f2b4a6e0d73");
        var start = new DateTime(2026, 5, 17, 12, 0, 0, DateTimeKind.Utc);
        var now = start;
        var asked = 0;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == SwitchModelRoute) return TheBrokersAnswerToAKeysSwitch();
            if (req.RequestUri!.AbsolutePath != TokenRoute.Path) return JsonResponse("[]");
            asked++;
            return TokenRoute.Granted($"key-token-for-{TokenRoute.Read(req).Fields.GetValueOrDefault("model")}", lifetime);
        }, clock: () => now);

        await client.SwitchModelAsync(modelId);
        now = start.AddSeconds(lifetime - 61);
        (await client.GetTokenAsync()).Should().Be($"key-token-for-{modelId}");
        asked.Should().Be(1, "the new model's token is held until a minute before the lifetime its answer states");

        now = start.AddSeconds(lifetime - 60);
        await client.GetTokenAsync();
        asked.Should().Be(2);
    }

    [Fact]
    public async Task SwitchModelAsync_ToAModelTheKeyMayNotEnter_ShowsThePlatformsRefusal_AndStaysInTheModelItWasIn()
    {
        const string refusal = "This key may not enter that model";
        var forbidden = Guid.Parse("e5a2c9d0-7b14-4f63-8e2a-0c9d1b7f4a58");
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath switch
        {
            TokenRoute.Path => TokenRoute.Read(req).Fields.GetValueOrDefault("model") == forbidden.ToString()
                ? TokenRoute.Refused(HttpStatusCode.BadRequest, "invalid_request", refusal)
                : TokenResponse(ServiceToken),
            SwitchModelRoute => TheBrokersAnswerToAKeysSwitch(),
            _ => JsonResponse("[]"),
        });
        await client.GetTokenAsync();

        var switching = () => client.SwitchModelAsync(forbidden);

        (await switching.Should().ThrowAsync<KeyRefusedException>()).Which.Message.Should().Contain(refusal);
        (await client.GetTokenAsync()).Should().Be(ServiceToken);
    }

    private const string SwitchModelRoute = "/api/auth/switch-model";

    private static HttpResponseMessage TheBrokersAnswerToAKeysSwitch() => new(HttpStatusCode.BadRequest)
    {
        Content = new StringContent(
            """{"error":"Model switching via this endpoint is only supported for user tokens (got: api_key). A key's holder asks POST /oauth/token with grant_type client_credentials and the model it wants."}""",
            Encoding.UTF8, "application/json"),
    };

    [Fact]
    public async Task ShutdownMyceliumAsync_PostsToTheShutdownRoute()
    {
        var captured = await CaptureRequest(client => client.ShutdownMyceliumAsync());

        captured.Method.Should().Be(HttpMethod.Post);
        captured.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/mycelium/shutdown");
    }

    [Fact]
    public async Task StopServiceAsync_PostsToStopEndpoint()
    {
        var handlerId = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/mycelium/services/{handlerId}/stop");
            return Ok();
        });

        (await client.StopServiceAsync(handlerId)).Should().BeTrue();
    }

    [Fact]
    public async Task StartServiceAsync_PostsToStartEndpoint()
    {
        var handlerId = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/mycelium/services/{handlerId}/start");
            return Ok();
        });

        (await client.StartServiceAsync(handlerId)).Should().BeTrue();
    }

    [Fact]
    public async Task LoadLibrarySeedAsync_PostsToLoadEndpoint()
    {
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.RequestUri!.AbsoluteUri.Should().Contain("/api/mycelium/library-seeds/forest/load");
            return JsonResponse("{\"loaded\":true}");
        });

        var result = await client.LoadLibrarySeedAsync("forest");
        result.GetProperty("loaded").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task ReloadSeedsAsync_PostsToReloadEndpoint()
    {
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/mycelium/seeds/reload");
            return JsonResponse("{}");
        });

        await client.ReloadSeedsAsync();
    }

    [Fact]
    public async Task SetModelAsync_PostsRawJsonAndReturnsRawResponse()
    {
        var modelJson = "{\"Id\":\"...\"}";
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/model");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("response-payload", Encoding.UTF8, "application/json")
            };
        });

        var result = await client.SetModelAsync(modelJson);
        result.Should().Be("response-payload");
    }

    [Fact]
    public async Task ApplyFragmentAsync_PostsFragmentToModelFragmentEndpointAndReturnsCounts()
    {
        var fragmentJson =
            "{\"Name\":\"demo\",\"Things\":[{\"Id\":\"00000000-0000-0000-0000-000000000001\",\"Name\":\"a\"}],\"Relationships\":[]}";
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/model/fragment");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{\"thingsCreated\":1,\"thingsUpdated\":0,\"relationshipsCreated\":0}");
        });

        var result = await client.ApplyFragmentAsync(fragmentJson);

        capturedBody!.Value.GetProperty("Name").GetString().Should().Be("demo");
        capturedBody.Value.GetProperty("Things").GetArrayLength().Should().Be(1);
        result.GetProperty("thingsCreated").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task PromoteAsync_PostsWhatTravelsAndWhatToBuildItFrom()
    {
        var root = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/model/promote");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{\"modelId\":\"00000000-0000-0000-0000-0000000000a1\",\"modelName\":\"Willow Bend\"}");
        });

        var result = await client.PromoteAsync(root, "promoted", ["has", "studies"], "project.seed.json", "Willow Bend");

        capturedBody!.Value.GetProperty("RecordId").GetGuid().Should().Be(root);
        capturedBody.Value.GetProperty("Reason").GetString().Should().Be("promoted");
        capturedBody.Value.GetProperty("FollowedPredicateNames").EnumerateArray()
            .Select(name => name.GetString()).Should().Equal("has", "studies");
        capturedBody.Value.GetProperty("Template").GetString().Should().Be("project.seed.json");
        capturedBody.Value.GetProperty("ProjectName").GetString().Should().Be("Willow Bend");
        result.GetProperty("modelName").GetString().Should().Be("Willow Bend");
    }

    private static MyceliumClient ClientOfASlowPlatform(MockHttpMessageHandler withNoTimeLimit) =>
        new(MyceliumUrl, ApiKey,
            new MockHttpMessageHandler(request => request.RequestUri!.AbsolutePath == TokenRoute.Path
                ? TokenResponse(ServiceToken)
                : throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.")),
            transportWithNoTimeLimit: withNoTimeLimit);

    [Fact]
    public async Task Bug10628_A_promotion_that_takes_longer_than_the_time_limit_still_returns_its_answer()
    {
        var withNoTimeLimit = new MockHttpMessageHandler(_ => JsonResponse("{\"modelName\":\"Willow Bend\"}"));

        var promoted = await ClientOfASlowPlatform(withNoTimeLimit)
            .PromoteAsync(Guid.NewGuid(), "promoted", ["has"], "project.seed.json", "Willow Bend");

        promoted.GetProperty("modelName").GetString().Should().Be("Willow Bend");
        withNoTimeLimit.Requests.Should().ContainSingle()
            .Which.RequestUri!.AbsolutePath.Should().Be("/api/model/promote");
    }

    [Fact]
    public async Task A_prune_is_held_to_the_time_limit()
    {
        var withNoTimeLimit = new MockHttpMessageHandler(_ => JsonResponse("{}"));

        var pruning = () => ClientOfASlowPlatform(withNoTimeLimit).PruneAsync(Guid.NewGuid(), ["has"]);

        await pruning.Should().ThrowAsync<TaskCanceledException>();
        withNoTimeLimit.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task PruneAsync_PostsTheRootAndWhatTheWalkFollows()
    {
        var root = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/model/prune");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("""{"removed":[{"id":"00000000-0000-0000-0000-0000000000b1","name":"Site"}]}""");
        });

        var result = await client.PruneAsync(root, ["proposes", "has"]);

        capturedBody!.Value.GetProperty("RootThingId").GetGuid().Should().Be(root);
        capturedBody.Value.GetProperty("FollowedPredicateNames").EnumerateArray()
            .Select(name => name.GetString()).Should().Equal("proposes", "has");
        result.GetProperty("removed").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task IngestIfcAsync_PostsMultipartToTheIngestServiceWithBearer()
    {
        var tmp = Path.GetTempFileName();
        await File.WriteAllTextAsync(tmp, "ISO-10303-21;\nENDSEC;\n");
        try
        {
            HttpRequestMessage? captured = null;
            var (client, _) = NewClient(req =>
            {
                if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
                captured = req;
                return JsonResponse("{\"success\":true,\"thingsCreated\":5,\"thingsUpdated\":0,\"relationshipsCreated\":3}");
            });

            var result = await client.IngestIfcAsync("http://localhost:6100", tmp, "Demo", "merge");

            captured!.Method.Should().Be(HttpMethod.Post);
            captured.RequestUri!.AbsoluteUri.Should().Be("http://localhost:6100/ingest");
            captured.Headers.Authorization!.Scheme.Should().Be("Bearer");
            captured.Headers.Authorization.Parameter.Should().Be(ServiceToken);
            captured.Content.Should().BeAssignableTo<MultipartFormDataContent>();
            result.GetProperty("thingsCreated").GetInt32().Should().Be(5);
            result.GetProperty("relationshipsCreated").GetInt32().Should().Be(3);
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    [Fact]
    public async Task An_upload_is_sent_by_the_client_that_has_no_time_limit()
    {
        var tmp = Path.GetTempFileName();
        await File.WriteAllTextAsync(tmp, "ISO-10303-21;\nENDSEC;\n");
        try
        {
            var heldToATimeLimit = new MockHttpMessageHandler(_ => TokenResponse(ServiceToken));
            var withNoTimeLimit = new MockHttpMessageHandler(_ => JsonResponse("{\"success\":true}"));
            var client = new MyceliumClient(
                MyceliumUrl, ApiKey, heldToATimeLimit, transportWithNoTimeLimit: withNoTimeLimit);

            await client.IngestIfcAsync("http://localhost:6100", tmp, "Demo", "merge");

            var upload = withNoTimeLimit.Requests.Should().ContainSingle().Subject;
            upload.RequestUri!.AbsolutePath.Should().Be("/ingest");
            upload.Headers.GetValues(MyceliumClient.ProgramHeader).Should().ContainSingle(MyceliumClient.ProgramName);
            heldToATimeLimit.Requests.Should().ContainSingle()
                .Which.RequestUri!.AbsolutePath.Should().Be(TokenRoute.Path);
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    [Fact]
    public async Task SetPropertyAsync_PutsTypedValuePayload()
    {
        var thingId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Put);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/things/{thingId}/properties");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.SetPropertyAsync(thingId, "color", "System.String", "red");

        capturedBody!.Value.GetProperty("Name").GetString().Should().Be("color");
        capturedBody.Value.GetProperty("Type").GetString().Should().Be("vos.String", "the platform accepts only its own type names");
        capturedBody.Value.GetProperty("Value").GetString().Should().Be("red");
    }

    // Adding a property is a POST on the same path, because PUT answers 404 for one the Thing does not hold yet.
    [Fact]
    public async Task AddPropertyAsync_PostsTheTypedValueUnderThePlatformsTypeName()
    {
        var thingId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.AddPropertyAsync(thingId, "trees", "int", "120");

        captured!.Method.Should().Be(HttpMethod.Post);
        captured.RequestUri!.AbsolutePath.Should().Be($"/api/things/{thingId}/properties");
        capturedBody!.Value.GetProperty("Name").GetString().Should().Be("trees");
        capturedBody.Value.GetProperty("Type").GetString().Should().Be("vos.Integer");
        capturedBody.Value.GetProperty("Value").GetString().Should().Be("120");
    }

    [Fact]
    public async Task AddPropertyAsync_OnRefusal_ThrowsCarryingTheRoutesReason()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = new StringContent("{\"error\":\"Property already exists on the thing: trees\"}")
            });

        var act = async () => await client.AddPropertyAsync(Guid.NewGuid(), "trees", "int", "120");

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*already exists on the thing: trees*");
    }

    [Fact]
    public async Task SetPropertyAsync_OnRefusal_ThrowsCarryingTheRoutesReason()
    {
        var (client, _) = NewClient(req => req.RequestUri!.AbsolutePath == TokenRoute.Path
            ? TokenResponse(ServiceToken)
            : new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{\"error\":\"Property does not exist on the thing.\"}")
            });

        var act = async () => await client.SetPropertyAsync(Guid.NewGuid(), "trees", "int", "120");

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*does not exist on the thing*");
    }

    [Fact]
    public async Task SetRelationshipPropertyAsync_PutsTypedValuePayload()
    {
        var relId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Put);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/relationships/{relId}/properties");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.SetRelationshipPropertyAsync(relId, "note", "System.String", "hello");

        capturedBody!.Value.GetProperty("Name").GetString().Should().Be("note");
    }

    [Fact]
    public async Task SetDefaultPropertyModeAsync_IncludesRingBufferSizeAndSampleRateWhenSupplied()
    {
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.SetDefaultPropertyModeAsync("RingBuffer", ringBufferSize: 50, sampleRate: null);

        var body = capturedBody!.Value;
        body.GetProperty("Mode").GetString().Should().Be("RingBuffer");
        body.GetProperty("RingBufferSize").GetInt32().Should().Be(50);
        body.TryGetProperty("SampleRate", out _).Should().BeFalse();
    }

    [Fact]
    public async Task SetDefaultPropertyModeAsync_OmitsBothOptionsWhenNull()
    {
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.SetDefaultPropertyModeAsync("CurrentOnly");

        var body = capturedBody!.Value;
        body.GetProperty("Mode").GetString().Should().Be("CurrentOnly");
        body.TryGetProperty("RingBufferSize", out _).Should().BeFalse();
        body.TryGetProperty("SampleRate", out _).Should().BeFalse();
        body.TryGetProperty("FullHistoryVersionsInMemory", out _).Should().BeFalse();
        body.TryGetProperty("FullHistorySecondsInMemory", out _).Should().BeFalse();
    }

    [Fact]
    public async Task SetDefaultPropertyModeAsync_IncludesTheLimitsOnVersionsInMemoryWhenSupplied_AZeroAmongThem()
    {
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.SetDefaultPropertyModeAsync("FullHistory", fullHistoryVersionsInMemory: 5, fullHistorySecondsInMemory: 0);

        var body = capturedBody!.Value;
        body.GetProperty("FullHistoryVersionsInMemory").GetInt32().Should().Be(5);
        body.GetProperty("FullHistorySecondsInMemory").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task SetPropertyModeAsync_IncludesSampleRateWhenSupplied()
    {
        var thingId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.SetPropertyModeAsync(thingId, "temp", "SampledByObservations", sampleRate: 100);

        var body = capturedBody!.Value;
        body.GetProperty("Mode").GetString().Should().Be("SampledByObservations");
        body.GetProperty("SampleRate").GetInt32().Should().Be(100);
        body.TryGetProperty("SampleSeconds", out _).Should().BeFalse();
    }

    [Fact]
    public async Task SetPropertyModeAndDefault_IncludeSampleSecondsWhenSupplied()
    {
        var bodies = new List<JsonElement>();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            bodies.Add(ReadJsonBody(req));
            return JsonResponse("{}");
        });

        await client.SetPropertyModeAsync(Guid.NewGuid(), "temp", "SampledByTime", sampleSeconds: 30);
        await client.SetDefaultPropertyModeAsync("SampledByTime", sampleSeconds: 15);

        bodies.Select(body => body.GetProperty("SampleSeconds").GetInt32()).Should().Equal(30, 15);
    }

    [Fact]
    public async Task ChangePasswordAsync_PutsCurrentAndNewPassword()
    {
        var userId = Guid.NewGuid();
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Put);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/auth/users/{userId}/password");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("{}");
        });

        await client.ChangePasswordAsync(userId, "old", "new");

        var body = capturedBody!.Value;
        body.GetProperty("CurrentPassword").GetString().Should().Be("old");
        body.GetProperty("NewPassword").GetString().Should().Be("new");
    }

    [Fact]
    public async Task AdministerAccountsAsync_PostsTheActToTheAdministrationRoute()
    {
        JsonElement? capturedBody = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/auth/administration");
            capturedBody = ReadJsonBody(req);
            return JsonResponse("""{"said":"ada may now enter Site A"}""");
        });

        var answer = await client.AdministerAccountsAsync(new { view = "grant", record = "ada", model = "Site A" });

        answer.GetProperty("said").GetString().Should().Be("ada may now enter Site A");
        var body = capturedBody!.Value;
        body.GetProperty("view").GetString().Should().Be("grant");
        body.GetProperty("record").GetString().Should().Be("ada");
        body.GetProperty("model").GetString().Should().Be("Site A");
    }

    [Fact]
    public async Task AdministerAccountsAsync_OnRefusal_ThrowsWithTheRoutesOwnWords()
    {
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            return new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("""{"error":"There is no account named nobody"}""", Encoding.UTF8, "application/json"),
            };
        });

        var act = () => client.AdministerAccountsAsync(new { view = "delete", record = "nobody" });

        (await act.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().Contain("There is no account named nobody");
    }

    [Fact]
    public async Task SaveLibrarySeedAsync_PutsToLibrarySeedsEndpoint()
    {
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Put);
            req.RequestUri!.AbsoluteUri.Should().Contain("/api/mycelium/library-seeds/village");
            return JsonResponse("{}");
        });

        await client.SaveLibrarySeedAsync("village");
    }

    [Fact]
    public async Task DeleteThingAsync_SuccessReturnsTrue()
    {
        var id = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Delete);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/things/{id}");
            return Ok();
        });

        (await client.DeleteThingAsync(id)).Should().BeTrue();
    }

    [Fact]
    public async Task DeleteThingAsync_NotFoundReturnsFalse()
    {
        var (client, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path
                ? TokenResponse(ServiceToken)
                : new HttpResponseMessage(HttpStatusCode.NotFound));

        (await client.DeleteThingAsync(Guid.NewGuid())).Should().BeFalse();
    }

    [Fact]
    public async Task DeletePropertyAsync_EscapesPropertyName()
    {
        var thingId = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.RequestUri!.AbsoluteUri.Should().Contain("/api/things/").And.Contain("/properties/has%20space");
            return Ok();
        });

        (await client.DeletePropertyAsync(thingId, "has space")).Should().BeTrue();
    }

    [Fact]
    public async Task WriteFactAsync_PostsTheValueToThePropertysFactsAndKeepsTheSequenceNumberAnswered()
    {
        var thingId = Guid.NewGuid();
        string? sent = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Post);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/things/{thingId}/properties/has%20space/facts");
            sent = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"sequenceNumber":4812,"value":0.25}""", Encoding.UTF8, "application/json"),
            };
        });

        var sequenceNumber = await client.WriteFactAsync(thingId, "has space", 0.25);

        sequenceNumber.Should().Be(4812);
        JsonDocument.Parse(sent!).RootElement.GetProperty("Value").GetDouble().Should().Be(0.25);
    }

    [Fact]
    public async Task WriteFactAsync_ARefusalCarriesThePlatformsReason()
    {
        var (client, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path
                ? TokenResponse(ServiceToken)
                : new HttpResponseMessage(HttpStatusCode.MethodNotAllowed)
                {
                    Content = new StringContent("""{"error":"'quantityM3' takes Observations only."}""", Encoding.UTF8, "application/json"),
                });

        var refused = await client.Invoking(c => c.WriteFactAsync(Guid.NewGuid(), "quantityM3", 12.0))
            .Should().ThrowAsync<HttpRequestException>();

        refused.Which.Message.Should().Contain("'quantityM3' takes Observations only.");
    }

    [Fact]
    public async Task RetractPropertyAsync_DeletesThePropertyAndKeepsTheSequenceNumberAnswered()
    {
        var thingId = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Delete);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/things/{thingId}/properties/has%20space");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"sequenceNumber":4813,"message":"Deleted"}""", Encoding.UTF8, "application/json"),
            };
        });

        (await client.RetractPropertyAsync(thingId, "has space")).Should().Be(4813);
    }

    [Fact]
    public async Task RetractPropertyAsync_ARefusalCarriesThePlatformsReason()
    {
        var (client, _) = NewClient(req =>
            req.RequestUri!.AbsolutePath == TokenRoute.Path
                ? TokenResponse(ServiceToken)
                : new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("""{"error":"'North pond' holds no value of its own for 'lossFraction'."}""", Encoding.UTF8, "application/json"),
                });

        var refused = await client.Invoking(c => c.RetractPropertyAsync(Guid.NewGuid(), "lossFraction"))
            .Should().ThrowAsync<HttpRequestException>();

        refused.Which.Message.Should().Contain("holds no value of its own");
    }

    [Fact]
    public async Task DeleteRelationshipAsync_DeletesAtRelationshipEndpoint()
    {
        var id = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Delete);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/relationships/{id}");
            return Ok();
        });

        (await client.DeleteRelationshipAsync(id)).Should().BeTrue();
    }

    [Fact]
    public async Task DeleteRelationshipPropertyAsync_EscapesPropertyName()
    {
        var relId = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.RequestUri!.AbsoluteUri.Should().Contain($"/api/relationships/{relId}/properties/note");
            return Ok();
        });

        (await client.DeleteRelationshipPropertyAsync(relId, "note")).Should().BeTrue();
    }

    [Fact]
    public async Task DeleteRangeAsync_DeletesAtRangeEndpoint()
    {
        var thingId = Guid.NewGuid();
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Delete);
            req.RequestUri!.AbsoluteUri.Should().Contain($"/api/things/{thingId}/ranges/warm");
            return Ok();
        });

        (await client.DeleteRangeAsync(thingId, "warm")).Should().BeTrue();
    }

    [Fact]
    public async Task ClearModelAsync_DeletesModelEndpoint()
    {
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            req.Method.Should().Be(HttpMethod.Delete);
            req.RequestUri!.AbsoluteUri.Should().Be($"{MyceliumUrl}/api/model");
            return Ok();
        });

        var clearing = async () => await client.ClearModelAsync();

        await clearing.Should().NotThrowAsync();
    }

    [Fact]
    public async Task GetModelMutationsAsync_BothTimestamps_BuildsBothQueryParams()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("[]");
        });

        await client.GetModelMutationsAsync(
            startTime: new DateTime(2026, 5, 17, 10, 0, 0, DateTimeKind.Utc),
            endTime: new DateTime(2026, 5, 17, 18, 0, 0, DateTimeKind.Utc));

        captured!.RequestUri!.Query.Should().Contain("startTime=").And.Contain("endTime=");
    }

    [Fact]
    public async Task GetModelMutationsAsync_OnlyStartTime_BuildsSingleQueryParam()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("[]");
        });

        await client.GetModelMutationsAsync(startTime: DateTime.UtcNow, endTime: null);

        captured!.RequestUri!.Query.Should().Contain("startTime=").And.NotContain("endTime=");
    }

    [Fact]
    public async Task GetModelMutationsAsync_OnlyEndTime_BuildsSingleQueryParam()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("[]");
        });

        await client.GetModelMutationsAsync(startTime: null, endTime: DateTime.UtcNow);

        captured!.RequestUri!.Query.Should().Contain("endTime=").And.NotContain("startTime=");
    }

    [Fact]
    public async Task GetModelMutationsAsync_NeitherTimestamp_NoQueryString()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("[]");
        });

        await client.GetModelMutationsAsync();

        captured!.RequestUri!.Query.Should().BeEmpty();
    }

    [Fact]
    public async Task GetThingMutationsAsync_RoutesToThingMutationsEndpoint()
    {
        var thingId = Guid.NewGuid();
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("[]");
        });

        await client.GetThingMutationsAsync(thingId);

        captured!.RequestUri!.AbsolutePath.Should().Be($"/api/things/{thingId}/mutations");
    }

    [Fact]
    public async Task GetRelationshipMutationsAsync_RoutesToRelationshipMutationsEndpoint()
    {
        var relId = Guid.NewGuid();
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("[]");
        });

        await client.GetRelationshipMutationsAsync(relId);

        captured!.RequestUri!.AbsolutePath.Should().Be($"/api/relationships/{relId}/mutations");
    }

    [Fact]
    public async Task GetPropertyVersionsAsync_RoutesToVersionsEndpoint()
    {
        var thingId = Guid.NewGuid();
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("[]");
        });

        await client.GetPropertyVersionsAsync(thingId, "temp");

        captured!.RequestUri!.AbsolutePath.Should().Be($"/api/things/{thingId}/properties/temp/versions");
    }

    [Fact]
    public async Task GetModelAtTimeAsync_WithTimestamp_AppendsQuery()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("{}");
        });

        await client.GetModelAtTimeAsync(new DateTime(2026, 5, 17, 12, 0, 0, DateTimeKind.Utc));

        captured!.RequestUri!.Query.Should().StartWith("?timestamp=");
    }

    [Fact]
    public async Task GetModelAtTimeAsync_NoTimestamp_NoQueryString()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("{}");
        });

        await client.GetModelAtTimeAsync();

        captured!.RequestUri!.Query.Should().BeEmpty();
    }

    [Fact]
    public Task Bug10864_The_model_is_read_at_a_time_whose_zone_offset_carries_a_plus_sign() =>
        ATimeAheadOfUniversalTimeArrivesWholeAsync((client, time) => client.GetModelAtTimeAsync(time));

    [Fact]
    public Task Bug10864_A_Thing_is_read_at_a_time_whose_zone_offset_carries_a_plus_sign() =>
        ATimeAheadOfUniversalTimeArrivesWholeAsync((client, time) => client.GetThingAtTimeAsync(Guid.NewGuid(), time));

    // A local time is written with the zone of the machine, so the test names the zone rather than take the one it runs in.
    private static async Task ATimeAheadOfUniversalTimeArrivesWholeAsync(Func<MyceliumClient, DateTime, Task> readAsync)
    {
        var zoneOfTheMachine = Environment.GetEnvironmentVariable("TZ");
        try
        {
            Environment.SetEnvironmentVariable("TZ", "Asia/Kolkata");
            TimeZoneInfo.ClearCachedData();
            var time = new DateTime(2026, 5, 17, 12, 0, 0, DateTimeKind.Local);
            var written = time.ToString("O");
            written.Should().EndWith("+05:30");
            HttpRequestMessage? captured = null;
            var (client, _) = NewClient(req =>
            {
                if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
                captured = req;
                return JsonResponse("{}");
            });

            await readAsync(client, time);

            WebUtility.UrlDecode(captured!.RequestUri!.Query).Should().Be($"?timestamp={written}");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TZ", zoneOfTheMachine);
            TimeZoneInfo.ClearCachedData();
        }
    }

    [Fact]
    public async Task GetEngineMetricsAsync_CallsTheSummaryRoute()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("{}");
        });

        await client.GetEngineMetricsAsync();

        captured!.RequestUri!.AbsolutePath.Should().Be("/api/engines/metrics");
        captured.Headers.Authorization.Should().NotBeNull();
    }

    [Fact]
    public async Task GetEngineReactorsAsync_CallsTheReactorsRoute()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("{}");
        });

        await client.GetEngineReactorsAsync();

        captured!.RequestUri!.AbsolutePath.Should().Be("/api/engines/metrics/reactors");
        captured.Headers.Authorization.Should().NotBeNull();
    }

    [Fact]
    public async Task GetSnapshotResolutionMetricsAsync_CallsTheResolutionMetricsRoute()
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("{}");
        });

        await client.GetSnapshotResolutionMetricsAsync();

        captured!.RequestUri!.AbsolutePath.Should().Be("/api/snapshots/resolution/metrics");
        captured.Headers.Authorization.Should().NotBeNull();
    }

    private static (MyceliumClient client, MockHttpMessageHandler handler) NewClient(
        Func<HttpRequestMessage, HttpResponseMessage> respond,
        string? apiKey = ApiKey,
        string myceliumUrl = MyceliumUrl,
        Func<DateTime>? clock = null)
    {
        var handler = new MockHttpMessageHandler(respond);
        var client = new MyceliumClient(myceliumUrl, apiKey, handler, clock);
        return (client, handler);
    }

    private async Task<HttpRequestMessage> CaptureRequest(Func<MyceliumClient, Task> call)
    {
        HttpRequestMessage? captured = null;
        var (client, _) = NewClient(req =>
        {
            if (req.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenResponse(ServiceToken);
            captured = req;
            return JsonResponse("{}");
        });

        await call(client);

        captured.Should().NotBeNull();
        return captured!;
    }

    private async Task VerifyGetEndpointHit(string expectedPath, Func<MyceliumClient, Task> call)
    {
        var captured = await CaptureRequest(call);

        captured.Method.Should().Be(HttpMethod.Get);
        captured.RequestUri!.AbsolutePath.Should().Be(expectedPath);
    }

    private static HttpResponseMessage Ok() => new(HttpStatusCode.OK);

    private static HttpResponseMessage JsonResponse(string json)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static HttpResponseMessage TokenResponse(string token) => TokenRoute.Granted(token);

    // The platform answers a refused mode with the modes it accepts, and the
    // default status-code check discards that body — leaving the operator a bare "400 (Bad Request)".
    [Fact]
    public async Task EnsureSuccessCarryingTheReason_OnRefusal_KeepsWhatThePlatformSaid()
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(
                """{"error":"Invalid mode: everyotherchange","availableModes":["CurrentOnly","FullHistory"]}""",
                Encoding.UTF8, "application/json"),
        };

        var act = () => MyceliumClient.EnsureSuccessCarryingTheReasonAsync(refusal);

        (await act.Should().ThrowAsync<HttpRequestException>()).Which.Message
            .Should().Contain("400")
            .And.Contain("Invalid mode: everyotherchange")
            .And.Contain("CurrentOnly");
    }

    [Fact]
    public async Task EnsureSuccessCarryingTheReason_OnRefusalWithNoBody_StillNamesTheStatus()
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("") };

        var act = () => MyceliumClient.EnsureSuccessCarryingTheReasonAsync(refusal);

        (await act.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().Contain("403");
    }

    [Fact]
    public async Task EnsureSuccessCarryingTheReason_OnSuccess_DoesNotThrow()
    {
        var act = () => MyceliumClient.EnsureSuccessCarryingTheReasonAsync(JsonResponse("""{"Mode":"CurrentOnly"}"""));

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task ReportActivity_PostsTheIdentifierOfTheThingTheKindsRoleBinds()
    {
        var action = Guid.NewGuid();
        var model = new AModelBindingAnActivityKind(action);

        var reported = await model.Client.ReportActivityAsync(OperatorActivityRoles.ActionActivity, "list things", succeeded: true);

        reported.Should().BeTrue();
        model.Reads.Should().ContainSingle().Which.Should().Be($"/api/things?boundBy={OperatorActivityRoles.ActionActivity}");
        var report = model.Reports.Should().ContainSingle().Subject;
        report.GetProperty("kind").GetString().Should().Be(action.ToString());
        report.GetProperty("description").GetString().Should().Be("list things");
        report.GetProperty("succeeded").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task ReportActivity_ReadsTheKindOnceAndHoldsIt()
    {
        var action = Guid.NewGuid();
        var model = new AModelBindingAnActivityKind(action);

        await model.Client.ReportActivityAsync(OperatorActivityRoles.ActionActivity, "list things", succeeded: true);
        await model.Client.ReportActivityAsync(OperatorActivityRoles.ActionActivity, "list models", succeeded: true);

        model.Reads.Should().ContainSingle();
        model.Reports.Select(report => report.GetProperty("kind").GetString()).Should().Equal(action.ToString(), action.ToString());
    }

    [Fact]
    public async Task ReportActivity_SendsNothingWhereTheModelBindsNoKindToTheRole()
    {
        var model = new AModelBindingAnActivityKind(null);

        var reported = await model.Client.ReportActivityAsync(OperatorActivityRoles.SignInActivity);

        reported.Should().BeFalse();
        model.Reads.Should().ContainSingle();
        model.Reports.Should().BeEmpty();
    }

    [Fact]
    public async Task ReportActivity_AKindRefusedOnceTheModelBindsAnotherIsReadAgainAndSentOnceMore()
    {
        var before = Guid.NewGuid();
        var after = Guid.NewGuid();
        var model = new AModelBindingAnActivityKind(before);
        await model.Client.ReportActivityAsync(OperatorActivityRoles.ActionActivity, "list things", succeeded: true);

        model.Bound = after;
        var reported = await model.Client.ReportActivityAsync(OperatorActivityRoles.ActionActivity, "list models", succeeded: true);

        reported.Should().BeTrue();
        model.Reads.Should().HaveCount(2);
        model.Reports.Select(report => report.GetProperty("kind").GetString())
            .Should().Equal(before.ToString(), before.ToString(), after.ToString());
        model.Reports[^1].GetProperty("description").GetString().Should().Be("list models");
    }

    [Fact]
    public async Task ReportActivity_ARefusalWhileTheModelBindsTheSameKindIsAnErrorAndIsNotSentAgain()
    {
        var model = new AModelBindingAnActivityKind(Guid.NewGuid()) { Takes = _ => HttpStatusCode.BadRequest };

        var reporting = () => model.Client.ReportActivityAsync(OperatorActivityRoles.ActionActivity, description: null);

        (await reporting.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().Contain("400");
        model.Reads.Should().HaveCount(2);
        model.Reports.Should().ContainSingle();
    }

    [Fact]
    public async Task ReportActivity_AKindRefusedOnceTheModelBindsNoneIsNotSentAgain()
    {
        var model = new AModelBindingAnActivityKind(Guid.NewGuid());
        await model.Client.ReportActivityAsync(OperatorActivityRoles.ActionActivity, "list things", succeeded: true);

        model.Bound = null;
        var reported = await model.Client.ReportActivityAsync(OperatorActivityRoles.ActionActivity, "list models", succeeded: true);

        reported.Should().BeFalse();
        model.Reads.Should().HaveCount(2);
        model.Reports.Should().HaveCount(2);
    }

    private sealed class AModelBindingAnActivityKind
    {
        public Guid? Bound;
        public Func<string?, HttpStatusCode> Takes;
        public List<string> Reads { get; } = [];
        public List<JsonElement> Reports { get; } = [];
        public MyceliumClient Client { get; }

        public AModelBindingAnActivityKind(Guid? bound)
        {
            Bound = bound;
            Takes = kind => kind == Bound?.ToString() ? HttpStatusCode.Accepted : HttpStatusCode.BadRequest;
            (Client, _) = NewClient(Answer);
        }

        private HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == TokenRoute.Path) return TokenResponse(ServiceToken);
            if (request.Method == HttpMethod.Get && path == "/api/things")
            {
                Reads.Add(request.RequestUri.PathAndQuery);
                return Bound is { } kind
                    ? JsonResponse($$"""{"Id":"{{kind}}","Name":"Action"}""")
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            }
            if (request.Method != HttpMethod.Post || path != "/api/operator-activity")
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            var report = ReadJsonBody(request);
            Reports.Add(report);
            return new HttpResponseMessage(Takes(report.GetProperty("kind").GetString()));
        }
    }

    [Fact]
    public async Task EveryRequest_NamesTaprootAsTheProgram()
    {
        var captured = await CaptureRequest(client => client.GetAllThingsAsync());

        captured.Headers.GetValues(MyceliumClient.ProgramHeader).Should().ContainSingle(MyceliumClient.ProgramName);
    }

    [Fact]
    public async Task ReportActivity_ARefusalIsAnError()
    {
        var model = new AModelBindingAnActivityKind(Guid.NewGuid()) { Takes = _ => HttpStatusCode.Forbidden };

        var reporting = () => model.Client.ReportActivityAsync(OperatorActivityRoles.SignInActivity);

        await reporting.Should().ThrowAsync<HttpRequestException>();
        model.Reports.Should().ContainSingle();
    }

    private static JsonElement ReadJsonBody(HttpRequestMessage req)
    {
        var raw = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
        return JsonSerializer.Deserialize<JsonElement>(raw);
    }
}
