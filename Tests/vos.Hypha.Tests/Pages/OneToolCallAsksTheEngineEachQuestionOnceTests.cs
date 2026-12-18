using System.Collections.Concurrent;
using FluentAssertions;
using vos.Hypha.Registry;
using vos.Hypha.Tools.Pages;
using vos.PlatformClient;
using vos.Tests.Shared;
using Xunit;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Pages;

public class OneToolCallAsksTheEngineEachQuestionOnceTests
{
    private const string NavigationSelector = """{"select":"navigation"}""";
    private const string AnotherSelector = """{"select":"one page"}""";
    private const string RangesOfAThing = "/api/things/1c8b31fc-7770-50e8-9a9c-b21491c9bc61/ranges";
    private const string ThingsInAState = "/api/states/RunningLow/things";
    private const string TemporalRead = "/api/temporal/reduce";

    [Fact]
    public async Task Reading_a_page_by_name_for_a_Thing_by_name_asks_the_engine_no_question_twice()
    {
        var page = MyceliumAnsweringFromTheRecording.FirstPage;

        var asked = await AskedByAsync("read_page", new Dictionary<string, object?>
        {
            ["page"] = page.GetProperty("name").GetString(),
            ["scopes"] = new[] { page.GetProperty("scopes")[0].GetProperty("name").GetString() },
        });

        asked.Should().NotBeEmpty().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Reading_a_page_across_everything_it_compares_asks_the_engine_no_question_twice()
    {
        var asked = await AskedByAsync("read_page", new Dictionary<string, object?>
        {
            ["page"] = MyceliumAnsweringFromTheRecording.FirstPage.GetProperty("name").GetString(),
        });

        asked.Should().NotBeEmpty().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Listing_the_pages_asks_the_engine_no_question_twice()
    {
        var asked = await AskedByAsync("list_pages", new Dictionary<string, object?>());

        asked.Should().NotBeEmpty().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task A_selection_asked_again_is_answered_with_the_first_answer_and_the_sequence_number_it_was_read_at()
    {
        var engine = new EngineNumberingItsAnswers();
        var reads = new MyceliumPageReads(engine.Client, PersonalDetails.None);

        var first = await reads.SelectAsync(NavigationSelector, CancellationToken.None);
        var again = await reads.SelectAsync(NavigationSelector, CancellationToken.None);

        again.Should().Be(first);
        engine.Asked.Should().ContainSingle();
        reads.SequenceNumberLastRead.Should().Be(1);
    }

    [Fact]
    public async Task A_different_selection_is_asked_of_the_engine()
    {
        var engine = new EngineNumberingItsAnswers();
        var reads = new MyceliumPageReads(engine.Client, PersonalDetails.None);

        var navigation = await reads.SelectAsync(NavigationSelector, CancellationToken.None);
        var page = await reads.SelectAsync(AnotherSelector, CancellationToken.None);

        page.Should().NotBe(navigation);
        engine.Asked.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(RangesOfAThing)]
    [InlineData(ThingsInAState)]
    [InlineData(ThingsInAState + "?type=Reservoir&countOnly=true")]
    public async Task A_path_fetched_again_is_answered_with_the_first_answer(string path)
    {
        var engine = new EngineNumberingItsAnswers();
        var reads = new MyceliumPageReads(engine.Client, PersonalDetails.None);

        var first = await reads.GetAsync(path, CancellationToken.None);
        var again = await reads.GetAsync(path, CancellationToken.None);

        again.Should().Be(first);
        engine.Asked.Should().ContainSingle();
    }

    [Fact]
    public async Task A_state_asked_with_a_different_narrowing_is_asked_of_the_engine()
    {
        var engine = new EngineNumberingItsAnswers();
        var reads = new MyceliumPageReads(engine.Client, PersonalDetails.None);

        var everyThing = await reads.GetAsync(ThingsInAState, CancellationToken.None);
        var narrowed = await reads.GetAsync(ThingsInAState + "?type=Reservoir", CancellationToken.None);

        narrowed.Should().NotBe(everyThing);
        engine.Asked.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_question_posted_again_with_the_same_body_is_answered_with_the_first_answer_and_another_body_is_asked()
    {
        var engine = new EngineNumberingItsAnswers();
        var reads = new MyceliumPageReads(engine.Client, PersonalDetails.None);

        var first = await reads.PostAsync(TemporalRead, """{"reduction":"sum"}""", CancellationToken.None);
        var again = await reads.PostAsync(TemporalRead, """{"reduction":"sum"}""", CancellationToken.None);
        var another = await reads.PostAsync(TemporalRead, """{"reduction":"mean"}""", CancellationToken.None);

        again.Should().Be(first);
        another.Should().NotBe(first);
        engine.Asked.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_question_asked_again_while_the_first_asking_is_unanswered_waits_for_that_answer()
    {
        var engine = new EngineNumberingItsAnswers(answersWhenReleased: true);
        var reads = new MyceliumPageReads(engine.Client, PersonalDetails.None);

        var first = reads.GetAsync(RangesOfAThing, CancellationToken.None);
        var again = reads.GetAsync(RangesOfAThing, CancellationToken.None);
        engine.Release();

        (await again).Should().Be(await first);
        engine.Asked.Should().ContainSingle();
    }

    [Fact]
    public async Task The_reads_of_another_tool_call_ask_the_engine_again()
    {
        var engine = new EngineNumberingItsAnswers();

        var before = await new MyceliumPageReads(engine.Client, PersonalDetails.None).SelectAsync(NavigationSelector, CancellationToken.None);
        var after = await new MyceliumPageReads(engine.Client, PersonalDetails.None).SelectAsync(NavigationSelector, CancellationToken.None);

        after.Should().NotBe(before);
        engine.Asked.Should().HaveCount(2);
    }

    private static async Task<IReadOnlyList<string>> AskedByAsync(string tool, Dictionary<string, object?> arguments)
    {
        var asked = new ConcurrentQueue<string>();
        await using var server = await StartAsync(MyceliumFor(() => "viewer", request =>
        {
            asked.Enqueue(Question(request));
            return MyceliumAnsweringFromTheRecording.Answer(request);
        }));

        var answer = await server.Client.CallToolAsync(tool, arguments);

        answer.IsError.Should().NotBe(true, TextOf(answer));
        return asked.ToList();
    }

    private static string Question(HttpRequestMessage request) =>
        $"{request.Method} {request.RequestUri!.PathAndQuery} {request.Content?.ReadAsStringAsync().GetAwaiter().GetResult()}";

    private sealed class EngineNumberingItsAnswers
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _answers;

        public EngineNumberingItsAnswers(bool answersWhenReleased = false)
        {
            if (!answersWhenReleased) _released.SetResult();
            Client = ServerProgram.ClientFor(MyceliumUrl, ApiKey, MockHttpMessageHandler.AnsweringAsynchronously(AnswerAsync));
        }

        public MyceliumClient Client { get; }

        public ConcurrentQueue<string> Asked { get; } = new();

        public void Release() => _released.TrySetResult();

        private async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request)
        {
            if (request.RequestUri!.AbsolutePath == TokenRoute.Path) return TokenRoute.Granted(TokenFor("viewer"));

            Asked.Enqueue(Question(request));
            var number = Interlocked.Increment(ref _answers);
            await _released.Task;
            return request.RequestUri.AbsolutePath == "/api/snapshots"
                ? Json($$"""{"snapshot":{"relationships":[],"things":[{{number}}]},"watermark":{{number}}}""")
                : Json($$"""{"answer":{{number}}}""");
        }
    }
}
