using System.Net;
using System.Text;
using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Tributary.Services;
using vos.Tests.Shared;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace vos.Service.Tributary.Tests;

public class MyceliumClientTests
{

    [Fact]
    public async Task FindThingByNameAsync_WhenMyceliumReturnsThing_ReturnsParsedThing()
    {
        var thingId = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/things")
            {
                var json = $$"""{"Id":"{{thingId}}","Name":"OpenMeteoEndpoint"}""";
                return JsonResponse(json);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var sut = CreateClient(handler);
        var result = await sut.FindThingByNameAsync("OpenMeteoEndpoint");

        result.Failure.Should().BeNull();
        result.Thing.Should().Be(new MyceliumClient.MyceliumThing(thingId, "OpenMeteoEndpoint"));
    }

    [Fact]
    public async Task FindThingByNameAsync_NotFound_AnswersThatNoThingHasTheName()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var sut = CreateClient(handler);

        (await sut.FindThingByNameAsync("Missing")).Should().Be(ThingLookup.Absent);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, """{"error":"Two Things are named Spring."}""", "409: Two Things are named Spring.", false)]
    [InlineData(HttpStatusCode.Forbidden, "", "HTTP 403", false)]
    [InlineData(HttpStatusCode.InternalServerError, "", "HTTP 500", true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "<html>busy</html>", "HTTP 503", true)]
    public async Task Bug9948_a_refused_lookup_by_name_is_a_failure_and_never_reads_as_absent(
        HttpStatusCode status, string answer, string reason, bool canBeTriedAgain)
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(answer, Encoding.UTF8, "application/json")
        });
        var sut = CreateClient(handler);

        var result = await sut.FindThingByNameAsync("Spring");

        result.Thing.Should().BeNull();
        result.Failure.Should().Be(reason);
        result.CanBeTriedAgain.Should().Be(canBeTriedAgain);
    }

    [Theory]
    [InlineData("[1,2,3]")]
    [InlineData("""{"Name":"NoIdHere"}""")]
    [InlineData("""{"Id":"not-a-guid","Name":"X"}""")]
    [InlineData("""{"Id":"6f9619ff-8b86-d011-b42d-00c04fc964ff"}""")]
    [InlineData("<html>not a thing</html>")]
    public async Task Bug9948_a_found_answer_that_names_no_thing_is_a_failure(string answer)
    {
        var handler = new MockHttpMessageHandler(_ => JsonResponse(answer));
        var sut = CreateClient(handler);

        var result = await sut.FindThingByNameAsync("Anything");

        result.Thing.Should().BeNull();
        result.Failure.Should().NotBeNull();
    }

    [Fact]
    public async Task Bug9948_a_lookup_the_broker_never_answered_is_a_failure_that_can_be_tried_again()
    {
        var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("connection refused"));
        var sut = CreateClient(handler);

        var result = await sut.FindThingByNameAsync("X");

        result.Failure.Should().Be("The broker could not be reached: connection refused");
        result.CanBeTriedAgain.Should().BeTrue();
    }

    [Fact]
    public async Task FindThingByNameAsync_CaseInsensitiveIdNameKeys_ParsesThing()
    {
        var thingId = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(_ =>
            JsonResponse($$"""{"id":"{{thingId}}","name":"lowercase"}"""));
        var sut = CreateClient(handler);

        var result = await sut.FindThingByNameAsync("lowercase");

        result.Thing!.Value.Name.Should().Be("lowercase");
    }

    [Fact]
    public async Task ReadThingAsync_ReadsTheThingByItsIdentifier()
    {
        var thingId = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(request =>
            request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == $"/api/things/{thingId}"
                ? JsonResponse($$"""{"Id":"{{thingId}}","Name":"Sensor-1"}""")
                : new HttpResponseMessage(HttpStatusCode.BadRequest));
        var sut = CreateClient(handler);

        (await sut.ReadThingAsync(thingId)).Thing.Should().Be(new MyceliumClient.MyceliumThing(thingId, "Sensor-1"));
    }

    [Fact]
    public async Task ReadThingAsync_NotFound_AnswersThatNoThingHasTheIdentifier()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var sut = CreateClient(handler);

        (await sut.ReadThingAsync(Guid.NewGuid())).Should().Be(ThingLookup.Absent);
    }

    [Fact]
    public async Task Bug9948_a_refused_read_by_identifier_is_a_failure_and_never_reads_as_absent()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var sut = CreateClient(handler);

        var result = await sut.ReadThingAsync(Guid.NewGuid());

        result.Failure.Should().Be("HTTP 503");
        result.CanBeTriedAgain.Should().BeTrue();
    }

    [Fact]
    public async Task GetEffectivePropertiesAsync_WhenMyceliumReturnsValueEnvelope_ExtractsValues()
    {
        var thingId = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == $"/api/things/{thingId}/properties")
            {
                var json = """
                {
                  "Endpoint.url": {"Value":"https://example.com/api"},
                  "Endpoint.httpMethod": {"Value":"GET"}
                }
                """;
                return JsonResponse(json);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var sut = CreateClient(handler);
        var result = await sut.GetEffectivePropertiesAsync(thingId);

        result.Should().NotBeNull();
        result!.Should().ContainKey("Endpoint.url");
        result!["Endpoint.url"].GetString().Should().Be("https://example.com/api");
        result["Endpoint.httpMethod"].GetString().Should().Be("GET");
    }

    [Fact]
    public async Task GetEffectivePropertiesAsync_NonSuccessStatus_ReturnsNull()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var sut = CreateClient(handler);

        (await sut.GetEffectivePropertiesAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task GetEffectivePropertiesAsync_NonObjectBody_ReturnsNull()
    {
        var handler = new MockHttpMessageHandler(_ => JsonResponse("[1,2,3]"));
        var sut = CreateClient(handler);

        (await sut.GetEffectivePropertiesAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task GetEffectivePropertiesAsync_TransportThrows_ReturnsNull()
    {
        var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("boom"));
        var sut = CreateClient(handler);

        (await sut.GetEffectivePropertiesAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task GetEffectivePropertiesAsync_PropertyMissingValueKey_IsSkipped()
    {
        var handler = new MockHttpMessageHandler(_ => JsonResponse("""
        {
          "good": {"Value":"v"},
          "bad":  {"NoValue":"x"}
        }
        """));
        var sut = CreateClient(handler);

        var result = await sut.GetEffectivePropertiesAsync(Guid.NewGuid());

        result.Should().NotBeNull();
        result!.Should().ContainKey("good");
        result.Should().NotContainKey("bad");
    }

    [Fact]
    public async Task RelateUnlessHeldAsync_PostsTheOneRelationshipToTheFragmentRoute()
    {
        var (subject, predicate, target) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        JsonElement? posted = null;
        var handler = new MockHttpMessageHandler(req =>
        {
            if (req.Method != HttpMethod.Post || req.RequestUri!.AbsolutePath != "/api/model/fragment")
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            posted = JsonDocument.Parse(req.Content!.ReadAsStringAsync().Result).RootElement.Clone();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var sut = CreateClient(handler);

        await sut.Invoking(client => client.RelateUnlessHeldAsync(subject, predicate, target)).Should().NotThrowAsync();

        var relationship = posted!.Value.GetProperty("Relationships").EnumerateArray().Should().ContainSingle().Subject;
        relationship.GetProperty("Subject").GetGuid().Should().Be(subject);
        relationship.GetProperty("Predicate").GetGuid().Should().Be(predicate);
        relationship.GetProperty("Target").GetGuid().Should().Be(target);
    }

    private const string TheBrokersReason = "Relationship target does not resolve";

    public static TheoryData<string> EveryWrite => new() { "apply a fragment", "relate unless held", "set a property's mode", "deposit an asset" };

    private static Task Write(MyceliumClient client, string write) => write switch
    {
        "apply a fragment" => client.ApplyFragmentAsync(new { Name = "observed" }),
        "relate unless held" => client.RelateUnlessHeldAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        "set a property's mode" => client.SetPropertyModeAsync(Guid.NewGuid(), "temp", "SampledByTime"),
        _ => client.DepositAssetAsync([1], "image/png"),
    };

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task A_write_the_broker_refuses_throws_with_its_status_and_reason(string write)
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent($$"""{"error":"{{TheBrokersReason}}"}""", Encoding.UTF8, "application/json")
        });

        var refused = await CreateClient(handler).Invoking(client => Write(client, write)).Should().ThrowAsync<HttpRequestException>();

        refused.Which.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        refused.Which.Message.Should().Contain(TheBrokersReason);
    }

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task A_write_the_broker_refuses_is_logged_once_as_a_warning_with_its_reason(string write)
    {
        var logger = new CapturingLogger<MyceliumClient>();
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent($$"""{"error":"{{TheBrokersReason}}"}""", Encoding.UTF8, "application/json")
        });

        await CreateClient(handler, logger: logger).Invoking(client => Write(client, write)).Should().ThrowAsync<HttpRequestException>();

        logger.Lines.Where(line => line.Contains(TheBrokersReason)).Should().ContainSingle();
        logger.ErrorLines.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task A_write_the_broker_cannot_be_reached_for_throws_and_is_logged_once_as_an_error(string write)
    {
        var logger = new CapturingLogger<MyceliumClient>();
        var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("broker unreachable"));

        var failed = await CreateClient(handler, logger: logger).Invoking(client => Write(client, write))
            .Should().ThrowAsync<HttpRequestException>();

        failed.Which.Message.Should().Contain("broker unreachable");
        logger.ErrorLines.Should().ContainSingle().Which.Should().Contain("broker unreachable");
    }

    [Theory]
    [MemberData(nameof(EveryWrite))]
    public async Task A_write_the_caller_cancels_is_cancelled(string write)
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Task Cancelled(MyceliumClient client) => write switch
        {
            "apply a fragment" => client.ApplyFragmentAsync(new { Name = "observed" }, cancellation.Token),
            "relate unless held" => client.RelateUnlessHeldAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), cancellation.Token),
            "set a property's mode" => client.SetPropertyModeAsync(Guid.NewGuid(), "temp", "SampledByTime", cancellationToken: cancellation.Token),
            _ => client.DepositAssetAsync([1], "image/png", cancellation.Token),
        };

        await CreateClient(handler).Invoking(Cancelled).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ApplyFragmentAsync_PostsTheFragmentToTheFragmentRoute()
    {
        string? posted = null;
        var handler = new MockHttpMessageHandler(req =>
        {
            if (req.Method != HttpMethod.Post || req.RequestUri!.AbsolutePath != "/api/model/fragment")
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            posted = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var sut = CreateClient(handler);

        await sut.Invoking(client => client.ApplyFragmentAsync(new { Name = "observed", Things = Array.Empty<object>() })).Should().NotThrowAsync();
        posted.Should().Be("""{"Name":"observed","Things":[]}""");
    }

    [Fact]
    public async Task SubmitObservationsAsync_PostsBatchToObservationsRoute()
    {
        var thingId = Guid.NewGuid();
        string path = string.Empty, body = string.Empty;
        var handler = new MockHttpMessageHandler(req =>
        {
            path = req.RequestUri!.AbsolutePath;
            body = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
            return JsonResponse("""{"accepted":2}""");
        });
        var sut = CreateClient(handler);

        var at = new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc);
        var ok = await sut.SubmitObservationsAsync(thingId, new[]
        {
            new ObservationSample("temp", 21.0, at),
            new ObservationSample("humidity", 55.0, at),
        });

        ok.Accepted.Should().BeTrue();
        path.Should().Be($"/api/things/{thingId}/observations");
        body.Should().Contain("\"property\":\"temp\"").And.Contain("\"value\":21").And.Contain("observedAt");
    }

    // The length is read before the body, because reading the body buffers it and gives it one.
    [Fact]
    public async Task SubmitObservationsAsync_StatesTheLengthOfTheBatch()
    {
        long? stated = null;
        var sut = CreateClient(new MockHttpMessageHandler(request =>
        {
            stated = request.Content!.Headers.ContentLength;
            return JsonResponse("""{"accepted":1}""");
        }));

        await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        stated.Should().BePositive("the broker waits behind deposits with a batch whose size it does not know");
    }

    [Fact]
    public async Task SubmitObservationsAsync_OmitsObservedAtWhenTheSampleHasNone()
    {
        var body = string.Empty;
        var handler = new MockHttpMessageHandler(req =>
        {
            body = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
            return JsonResponse("""{"accepted":1}""");
        });
        var sut = CreateClient(handler);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), new[]
        {
            new ObservationSample("temp", 21.0),
        });

        ok.Accepted.Should().BeTrue();
        body.Should().NotContain("observedAt",
            "sending it as null would be the wall clock by another name; leaving it out lets "
            + "Mycelium stamp the whole batch once from the model clock");
    }

    // A reshape's output arrives as JsonElement, so each value kind has to reach Mycelium as the
    // scalar it stands for rather than its JSON text.
    [Theory]
    [InlineData("\"hello\"", "\"hello\"")]
    [InlineData("42", "42")]
    [InlineData("3.5", "3.5")]
    [InlineData("true", "true")]
    [InlineData("false", "false")]
    [InlineData("null", "null")]
    [InlineData("[1,2,3]", "\"[1,2,3]\"")]
    public async Task SubmitObservationsAsync_JsonElementValue_SerializesByValueKind(
        string elementJson, string expectedValueJson)
    {
        var element = JsonDocument.Parse(elementJson).RootElement;

        var body = await CaptureObservationBody(element);

        body.Should().Contain($"\"value\":{expectedValueJson}");
    }

    [Fact]
    public async Task SubmitObservationsAsync_EmptyBatch_ShortCircuitsToTrue()
    {
        var called = false;
        var handler = new MockHttpMessageHandler(_ => { called = true; return JsonResponse("{}"); });
        var sut = CreateClient(handler);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), Array.Empty<ObservationSample>());

        ok.Accepted.Should().BeTrue();
        called.Should().BeFalse();
    }

    [Fact]
    public async Task SubmitObservationsAsync_NonSuccess_ReturnsFalse()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest));
        var sut = CreateClient(handler);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(),
            new[] { new ObservationSample("temp", 1.0, DateTime.UtcNow) });

        ok.Accepted.Should().BeFalse();
    }

    [Fact]
    public async Task SubmitObservationsAsync_TransportThrows_AnswersThatTheBrokerCouldNotBeReached()
    {
        var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("connection refused"));
        var sut = CreateClient(handler);

        var answer = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        answer.Accepted.Should().BeFalse();
        answer.Refusal.Should().Be("The broker could not be reached: connection refused");
        answer.CanBeTriedAgain.Should().BeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    public async Task A_refused_readings_write_says_whether_it_can_be_tried_again(HttpStatusCode status, bool canBeTriedAgain)
    {
        var sut = CreateClient(new MockHttpMessageHandler(_ => new HttpResponseMessage(status)));

        var answer = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        answer.Accepted.Should().BeFalse();
        answer.CanBeTriedAgain.Should().Be(canBeTriedAgain);
    }

    [Fact]
    public async Task SubmitObservationsAsync_Refused_AnswersWithTheBrokersReason()
    {
        const string reason = "The service Tributary may not write flowLitresPerSecond on Willow Bend spring, of kinds Spring.";
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent($$"""{"error":"{{reason}}"}""", Encoding.UTF8, "application/json")
        });
        var sut = CreateClient(handler);

        var answer = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        answer.Accepted.Should().BeFalse();
        answer.Refusal.Should().Be($"403: {reason}");
    }

    [Fact]
    public async Task Bug9815_a_refused_readings_write_whose_answer_holds_no_error_words_gives_its_status_alone()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent("<html><body><h1>403 Forbidden</h1></body></html>", Encoding.UTF8, "text/html")
        });
        var sut = CreateClient(handler);

        var answer = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        answer.Refusal.Should().Be("HTTP 403");
    }

    [Fact]
    public async Task SubmitObservationsAsync_QueueFullOnce_SendsTheSameBatchAgainAfterRetryAfter()
    {
        var bodies = new List<string>();
        var handler = new MockHttpMessageHandler(req =>
        {
            bodies.Add(req.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            return bodies.Count == 1 ? MyceliumStub.ReadingsQueueFull("1") : new HttpResponseMessage(HttpStatusCode.Accepted);
        });
        var clock = new ClockThatWaitsNoTime();
        var sut = CreateClient(handler, clock);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        ok.Accepted.Should().BeTrue();
        bodies.Should().HaveCount(2);
        bodies[1].Should().Be(bodies[0], "the batch sent again is the one the broker refused");
        clock.Waits.Should().Equal([TimeSpan.FromSeconds(1)], "the wait is the one Retry-After gave");
    }

    [Fact]
    public async Task SubmitObservationsAsync_QueueFullEveryTime_DropsTheBatchAfterTheBoundAndSaysSo()
    {
        var handler = new MockHttpMessageHandler(_ => MyceliumStub.ReadingsQueueFull("1"));
        var clock = new ClockThatWaitsNoTime();
        var logger = new CapturingLogger<MyceliumClient>();
        var sut = CreateClient(handler, clock, logger);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        ok.Accepted.Should().BeFalse();
        ok.HadNoRoom.Should().BeTrue();
        handler.Requests.Should().HaveCount(MyceliumClient.MostAttemptsAtOneBatch);
        clock.Waits.Should().HaveCount(MyceliumClient.MostAttemptsAtOneBatch - 1, "nothing is waited for after the last attempt");
        logger.Lines.Should().ContainSingle(line => line.Contains("Dropped") && line.Contains("attempts"));
    }

    [Fact]
    public async Task SubmitObservationsAsync_QueueFullWithoutRetryAfter_DropsTheBatchAtOnce()
    {
        var handler = new MockHttpMessageHandler(_ => MyceliumStub.ReadingsQueueFull(retryAfter: null));
        var clock = new ClockThatWaitsNoTime();
        var sut = CreateClient(handler, clock);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        ok.Accepted.Should().BeFalse();
        ok.HadNoRoom.Should().BeFalse("a broker that is stopping answers 503 too, and only one without room says when to come back");
        handler.Requests.Should().HaveCount(1);
        clock.Waits.Should().BeEmpty();
    }

    [Fact]
    public async Task SubmitObservationsAsync_RefusedForAnotherReasonWithRetryAfter_DropsTheBatchAtOnce()
    {
        var handler = new MockHttpMessageHandler(_ =>
        {
            var refusal = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            refusal.Headers.TryAddWithoutValidation("Retry-After", "1");
            return refusal;
        });
        var clock = new ClockThatWaitsNoTime();
        var sut = CreateClient(handler, clock);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        ok.Accepted.Should().BeFalse();
        ok.HadNoRoom.Should().BeFalse();
        handler.Requests.Should().HaveCount(1);
        clock.Waits.Should().BeEmpty();
    }

    [Fact]
    public async Task SubmitObservationsAsync_RetryAfterLongerThanTheLongestAllowed_DropsTheBatchAtOnce()
    {
        var handler = new MockHttpMessageHandler(_ => MyceliumStub.ReadingsQueueFull("3600"));
        var clock = new ClockThatWaitsNoTime();
        var sut = CreateClient(handler, clock);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        ok.Accepted.Should().BeFalse();
        ok.HadNoRoom.Should().BeTrue();
        handler.Requests.Should().HaveCount(1);
        clock.Waits.Should().BeEmpty();
    }

    [Fact]
    public async Task SubmitObservationsAsync_RetryAfterExactlyTheLongestAllowed_IsWaitedFor()
    {
        var longest = MyceliumClient.LongestWaitForARefusedBatch;
        var attempts = 0;
        var handler = new MockHttpMessageHandler(_ => ++attempts == 1
            ? MyceliumStub.ReadingsQueueFull(((int)longest.TotalSeconds).ToString())
            : new HttpResponseMessage(HttpStatusCode.Accepted));
        var clock = new ClockThatWaitsNoTime();
        var sut = CreateClient(handler, clock);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading());

        ok.Accepted.Should().BeTrue();
        clock.Waits.Should().Equal([longest]);
    }

    [Fact]
    public async Task SubmitObservationsAsync_CallGivenUpWhileTheQueueIsFull_DropsTheBatchWithoutSendingItAgain()
    {
        using var callGivenUp = new CancellationTokenSource();
        var handler = new MockHttpMessageHandler(_ =>
        {
            callGivenUp.Cancel();
            return MyceliumStub.ReadingsQueueFull("1");
        });
        var logger = new CapturingLogger<MyceliumClient>();
        var sut = CreateClient(handler, new ClockThatWaitsNoTime(), logger);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading(), callGivenUp.Token);

        ok.Accepted.Should().BeFalse();
        handler.Requests.Should().HaveCount(1);
        logger.Lines.Should().ContainSingle(line =>
            line.Contains("Dropped") && line.Contains("given up") && line.Contains("readings queue was full"));
    }

    [Fact]
    public async Task Bug8142_a_call_given_up_before_the_broker_answered_the_write_does_not_say_the_queue_was_full()
    {
        var thingId = Guid.NewGuid();
        using var callGivenUp = new CancellationTokenSource();
        var handler = new MockHttpMessageHandler(_ =>
        {
            callGivenUp.Cancel();
            throw new TaskCanceledException(
                "The request was canceled due to the configured HttpClient.Timeout of 30 seconds elapsing.",
                new TimeoutException());
        });
        var logger = new CapturingLogger<MyceliumClient>();
        var sut = CreateClient(handler, new ClockThatWaitsNoTime(), logger);

        var ok = await sut.SubmitObservationsAsync(thingId, OneReading(), callGivenUp.Token);

        ok.Accepted.Should().BeFalse();
        var dropped = logger.Lines.Should().ContainSingle(line => line.Contains("Dropped")).Subject;
        dropped.Should().NotContain("queue", "the broker refused nothing; it had not answered");
        dropped.Should().Contain("had not answered the write").And.Contain("1 observations").And.Contain(thingId.ToString());
    }

    [Fact]
    public async Task Bug8142_a_resent_write_given_up_before_the_broker_answered_it_does_not_say_the_queue_was_full()
    {
        using var callGivenUp = new CancellationTokenSource();
        var sends = 0;
        var handler = new MockHttpMessageHandler(_ =>
        {
            if (++sends == 1)
                return MyceliumStub.ReadingsQueueFull("1");
            callGivenUp.Cancel();
            throw new TaskCanceledException(
                "The request was canceled due to the configured HttpClient.Timeout of 30 seconds elapsing.",
                new TimeoutException());
        });
        var logger = new CapturingLogger<MyceliumClient>();
        var sut = CreateClient(handler, new ClockThatWaitsNoTime(), logger);

        var ok = await sut.SubmitObservationsAsync(Guid.NewGuid(), OneReading(), callGivenUp.Token);

        ok.Accepted.Should().BeFalse();
        handler.Requests.Should().HaveCount(2, "the refused batch was sent again before the call was given up");
        var dropped = logger.Lines.Should().ContainSingle(line => line.Contains("Dropped")).Subject;
        dropped.Should().NotContain("queue was full", "the broker had refused the first send but not answered the second");
        dropped.Should().Contain("had not answered the write");
    }

    [Fact]
    public async Task SetPropertyModeAsync_PutsModeToPropertyModeRoute()
    {
        var thingId = Guid.NewGuid();
        string path = string.Empty, body = string.Empty;
        var handler = new MockHttpMessageHandler(req =>
        {
            path = req.RequestUri!.AbsolutePath;
            body = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var sut = CreateClient(handler);

        await sut.Invoking(client => client.SetPropertyModeAsync(thingId, "temp", "SampledByTime", sampleSeconds: 60)).Should().NotThrowAsync();

        path.Should().Be($"/api/things/{thingId}/properties/temp/mode");
        var sent = JsonDocument.Parse(body).RootElement;
        sent.GetProperty("Mode").GetString().Should().Be("SampledByTime");
        sent.GetProperty("SampleSeconds").GetInt32().Should().Be(60);
    }

    [Fact]
    public async Task SetPropertyModeAsync_SendsNoSlotWhenNoneIsGiven()
    {
        var body = string.Empty;
        var handler = new MockHttpMessageHandler(req =>
        {
            body = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await CreateClient(handler).SetPropertyModeAsync(Guid.NewGuid(), "temp", "FullHistory");

        JsonDocument.Parse(body).RootElement.TryGetProperty("SampleSeconds", out _).Should().BeFalse();
    }

    [Fact]
    public async Task DepositAssetAsync_Accepted_ReturnsTheTicketAndSendsTheBytesVerbatim()
    {
        var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x00, 0xFF };
        byte[]? sent = null;
        string? sentContentType = null;
        var handler = new MockHttpMessageHandler(request =>
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/assets")
            {
                sent = request.Content!.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                sentContentType = request.Content.Headers.ContentType?.ToString();
                return new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = new StringContent(
                        """{"hash":"sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"}""",
                        Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var sut = CreateClient(handler);

        var ticket = await sut.DepositAssetAsync(bytes, "image/png");

        ticket.Should().Be("sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef");
        sent.Should().Equal(bytes);
        sentContentType.Should().Be("image/png");
    }

    [Fact]
    public async Task DepositAssetAsync_HashKeyInAnyCase_Parses()
    {
        var handler = new MockHttpMessageHandler(_ => JsonResponse("""{"Hash":"sha256:abc"}"""));
        var sut = CreateClient(handler);

        (await sut.DepositAssetAsync(new byte[] { 1 }, "application/octet-stream")).Should().Be("sha256:abc");
    }

    [Fact]
    public async Task DepositAssetAsync_AnAcceptedAnswerWithoutAHash_ThrowsAndIsLoggedOnceAsAWarning()
    {
        var logger = new CapturingLogger<MyceliumClient>();
        var handler = new MockHttpMessageHandler(_ => JsonResponse("""{"stored":true}"""));

        var refused = await CreateClient(handler, logger: logger).Invoking(client => client.DepositAssetAsync([1], "image/png"))
            .Should().ThrowAsync<HttpRequestException>();

        refused.Which.Message.Should().Contain("hash");
        logger.Lines.Where(line => line.Contains("answered no hash")).Should().ContainSingle();
        logger.ErrorLines.Should().BeEmpty();
    }

    // On a loaded build agent the broker can take up to fifteen seconds to answer a relationship write, and a
    // client that gave it ten would report the source as failed while the write went on to land.
    [Theory]
    [InlineData("FindThingByNameAsync")]
    [InlineData("RelateUnlessHeldAsync")]
    [InlineData("SetPropertyModeAsync")]
    [InlineData("GetEffectivePropertiesAsync")]
    public async Task Bug7873_every_broker_call_waits_the_thirty_seconds_the_forwarder_gives_the_call_around_it(string call)
    {
        var factory = new RecordingFactory(new MockHttpMessageHandler(_ => JsonResponse("{}")));
        var sut = new MyceliumClient(
            factory, Substitute.For<ILogger<MyceliumClient>>(), "http://localhost", new ClockThatWaitsNoTime(), new LaunchToken("test-token"));

        Task made = call switch
        {
            "FindThingByNameAsync" => sut.FindThingByNameAsync("a-thing"),
            "RelateUnlessHeldAsync" => sut.RelateUnlessHeldAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
            "SetPropertyModeAsync" => sut.SetPropertyModeAsync(Guid.NewGuid(), "level", "Live"),
            "GetEffectivePropertiesAsync" => sut.GetEffectivePropertiesAsync(Guid.NewGuid()),
            _ => throw new ArgumentOutOfRangeException(nameof(call)),
        };
        await made;

        factory.LastClient!.Timeout.Should().Be(TimeSpan.FromSeconds(30),
            "the broker on a loaded agent answers in up to fifteen seconds, and the forwarder waits ninety for the call");
    }

    private sealed class RecordingFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient? LastClient { get; private set; }

        public HttpClient CreateClient(string name) => LastClient = new HttpClient(handler, disposeHandler: false);
    }

    private static MyceliumClient CreateClient(
        HttpMessageHandler handler, ClockThatWaitsNoTime? clock = null, ILogger<MyceliumClient>? logger = null)
    {
        // Fresh HttpClient per CreateClient call so MyceliumClientBase.CreateAuthenticatedClientAsync
        // can set client.Timeout without tripping the "already started" guard on a reused client.
        var factory = new PerCallHttpClientFactory(handler);
        return new MyceliumClient(
            factory, logger ?? Substitute.For<ILogger<MyceliumClient>>(), "http://localhost",
            clock ?? new ClockThatWaitsNoTime(), new LaunchToken("test-token"));
    }

    private static ObservationSample[] OneReading() =>
        [new ObservationSample("temp", 21.0, new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc))];

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static async Task<string> CaptureObservationBody(object? value)
    {
        string capturedBody = string.Empty;
        var thingId = Guid.NewGuid();
        var handler = new MockHttpMessageHandler(req =>
        {
            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == $"/api/things/{thingId}/observations")
            {
                capturedBody = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
                return JsonResponse("""{"accepted":1}""");
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var sut = CreateClient(handler);
        await sut.SubmitObservationsAsync(thingId, new[] { new ObservationSample("p", value) });
        return capturedBody;
    }
}
