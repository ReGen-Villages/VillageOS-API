using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Forage.Helpers;
using vos.Service.Shared.Roles;
using Xunit;
using static vos.Service.Forage.Tests.ModelSnapshotStub;

namespace vos.Service.Forage.Tests;

// A run records its calls as answered before it resolves their words, so a word whose relationship was not written is
// never fetched again and only the model still holds it.
public class ResolveWordsAnEarlierRunLeftTests
{
    private const string Site = "WillowBend";
    private const string Spring = "WillowBend spring";
    private const string Coverage = "WillowBend spring × FlowSurvey";
    private const string MarkedDiscovered = "2026-08-27T09:00:00Z";
    private const string BeforeThat = "2026-08-27T08:00:00Z";
    private const string AfterThat = "2026-08-27T10:00:00Z";

    private sealed class Model
    {
        public Dictionary<string, Guid> Ids { get; } =
            new[]
            {
                Site, Spring, Coverage, "is", "Site", "Spring", "FlowRegime", "flowsAs", "steady", "flashy",
                "DiscoveredVocabulary", CoverageWords.Has, CoverageWords.AppliesTo,
            }.ToDictionary(name => name, _ => Guid.NewGuid(), StringComparer.Ordinal);

        public string? WordOnTheSite { get; init; }
        public string? WordOnTheSpring { get; init; }
        public string? SpringFlowsAs { get; init; }
        public string? SiteMarkedDiscoveredAt { get; init; }
        public string? SourceAnsweredAt { get; init; }
        public HttpStatusCode RelatingAnswers { get; init; } = HttpStatusCode.OK;

        public ConcurrentQueue<(Guid Subject, Guid Predicate, Guid Target)> Asked { get; } = new();

        public (Guid, Guid, Guid) Relationship(string subject, string member) => (Ids[subject], Ids["flowsAs"], Ids[member]);

        public HttpResponseMessage Route(HttpRequestMessage request)
        {
            if (RelationshipWrite.In(request) is { } write)
            {
                Asked.Enqueue(write.Relationship);
                return Answer(RelatingAnswers, RelatingAnswers == HttpStatusCode.OK ? "{}" : """{"error":"the platform's words"}""");
            }
            return RouteSnapshotRead(request, Ids, Edges(), SiteValues(), Archetypes(), Carried(),
                       [new Binding(PlatformRoles.Holding, CoverageWords.Has), new Binding(LandIntakeRoles.AppliesTo, CoverageWords.AppliesTo)])
                   ?? new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Answer(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        private Edge[] Edges() =>
        [
            new Edge(Site, "is", "Site"),
            new Edge(Site, CoverageWords.Has, Spring),
            new Edge(Spring, "is", "Spring"),
            new Edge("Site", "flowsAs", "FlowRegime"),
            new Edge("Spring", "flowsAs", "FlowRegime"),
            new Edge("FlowRegime", "is", "DiscoveredVocabulary"),
            new Edge("steady", "is", "FlowRegime"),
            new Edge("flashy", "is", "FlowRegime"),
            new Edge(Coverage, CoverageWords.AppliesTo, Spring),
            .. SpringFlowsAs is { } member ? new[] { new Edge(Spring, "flowsAs", member) } : [],
        ];

        private static Archetype[] Archetypes() =>
        [
            new("Site"),
            new("Spring"),
            new("FlowRegime", Values: new Dictionary<string, string> { [DiscoveredVocabularyResolver.ResolvedFromProperty] = "\"flowRegime\"" }),
            new("DiscoveredVocabulary", BoundBy: DiscoveredVocabularyResolver.DiscoveredVocabularyRole),
        ];

        private Dictionary<string, string> SiteValues()
        {
            var values = new Dictionary<string, string>();
            if (WordOnTheSite is { } word) values["flowRegime"] = $"\"{word}\"";
            if (SiteMarkedDiscoveredAt is { } instant) values["coverageMatchedAt"] = $"\"{instant}\"";
            return values;
        }

        private List<Carrying> Carried()
        {
            var carried = new List<Carrying>();
            if (WordOnTheSpring is { } word) carried.Add(new Carrying(Spring, "flowRegime", $"\"{word}\""));
            if (SourceAnsweredAt is { } instant)
            {
                carried.Add(new Carrying(Coverage, "lastAttemptAt", $"\"{instant}\""));
                carried.Add(new Carrying(Coverage, "resolvedAt", $"\"{BeforeThat}\""));
            }
            return carried;
        }
    }

    private static async Task<JsonElement> ResolveWordsAsync(Model model, object[]? resolved = null, bool toldTheSite = true)
    {
        await using var factory = new ForageWebApplicationFactory();
        await factory.InitializeAsync();
        factory.HandlerCallback = model.Route;
        using var client = factory.CreateClient();
        var inputs = new Dictionary<string, object> { ["resolved"] = resolved ?? [] };
        if (toldTheSite) inputs["site"] = new { id = model.Ids[Site], name = Site };

        var response = await client.PostAsJsonAsync("/handle", new
        {
            runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), @params = new { step = "resolveWords" }, inputs,
        });
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static object[] FetchedNow(Model model, string word) =>
    [
        new
        {
            subjectId = model.Ids[Spring], sourceId = Guid.NewGuid(), source = "FlowSurvey", subject = Spring,
            written = new { flowRegime = word },
        },
    ];

    private static string? ResultOf(JsonElement answer) => answer.GetProperty("result").GetString();

    private static IEnumerable<string?> WordsOn(JsonElement answer, string port) =>
        answer.GetProperty("outputs").GetProperty(port).EnumerateArray().Select(entry => entry.GetProperty("word").GetString());

    [Fact]
    public async Task A_word_the_site_holds_without_a_relationship_is_resolved_by_a_run_that_fetched_nothing()
    {
        var model = new Model { WordOnTheSite = "steady" };

        var answer = await ResolveWordsAsync(model);

        ResultOf(answer).Should().Be("success");
        model.Asked.Should().Equal(model.Relationship(Site, "steady"));
        WordsOn(answer, "written").Should().Equal("steady");
    }

    [Fact]
    public async Task A_word_a_thing_the_site_has_holds_without_a_relationship_is_resolved_by_a_run_that_fetched_nothing()
    {
        var model = new Model { WordOnTheSpring = "steady" };

        await ResolveWordsAsync(model);

        model.Asked.Should().Equal(model.Relationship(Spring, "steady"));
    }

    [Fact]
    public async Task A_relationship_a_person_set_stays_when_the_word_an_earlier_run_fetched_names_another_member()
    {
        var model = new Model { WordOnTheSpring = "steady", SpringFlowsAs = "flashy" };

        var answer = await ResolveWordsAsync(model);

        ResultOf(answer).Should().Be("success");
        model.Asked.Should().BeEmpty();
    }

    [Fact]
    public async Task A_word_fetched_now_is_resolved_and_not_the_older_one_the_thing_still_holds()
    {
        var model = new Model { WordOnTheSpring = "steady" };

        await ResolveWordsAsync(model, FetchedNow(model, "flashy"));

        model.Asked.Should().Equal(model.Relationship(Spring, "flashy"));
    }

    [Fact]
    public async Task A_step_told_no_site_resolves_only_what_was_fetched_now()
    {
        var model = new Model { WordOnTheSite = "steady" };

        await ResolveWordsAsync(model, FetchedNow(model, "flashy"), toldTheSite: false);

        model.Asked.Should().Equal(model.Relationship(Spring, "flashy"));
    }

    [Fact]
    public async Task An_earlier_word_whose_relationship_the_platform_did_not_answer_answers_a_failure_that_may_be_tried_again()
    {
        var model = new Model { WordOnTheSpring = "steady", RelatingAnswers = HttpStatusCode.ServiceUnavailable };

        var answer = await ResolveWordsAsync(model);

        ResultOf(answer).Should().Be("fail");
        answer.TryGetProperty("retry", out _).Should().BeTrue();
    }

    // Failing on it would leave the site awaiting discovery for ever, because every later run would meet the same word.
    [Fact]
    public async Task An_earlier_word_whose_relationship_the_platform_rejects_is_reported_and_does_not_fail_the_step()
    {
        var model = new Model { WordOnTheSpring = "steady", RelatingAnswers = HttpStatusCode.BadRequest };

        var answer = await ResolveWordsAsync(model);

        ResultOf(answer).Should().Be("success");
        WordsOn(answer, "refusedWords").Should().Equal("steady");
    }

    [Theory]
    [InlineData(null, BeforeThat, true)]
    [InlineData(MarkedDiscovered, AfterThat, true)]
    [InlineData(MarkedDiscovered, BeforeThat, false)]
    [InlineData(MarkedDiscovered, null, false)]
    public async Task An_earlier_word_refused_for_good_is_tried_and_reported_only_until_the_site_is_marked_discovered(
        string? siteMarkedDiscoveredAt, string? sourceAnsweredAt, bool reported)
    {
        var model = new Model
        {
            WordOnTheSpring = "steady", RelatingAnswers = HttpStatusCode.Forbidden,
            SiteMarkedDiscoveredAt = siteMarkedDiscoveredAt, SourceAnsweredAt = sourceAnsweredAt,
        };

        var answer = await ResolveWordsAsync(model);

        ResultOf(answer).Should().Be("success");
        model.Asked.Should().Equal(model.Relationship(Spring, "steady"));
        WordsOn(answer, "refusedWords").Should().Equal(reported ? ["steady"] : []);
    }

    [Theory]
    [InlineData(null, BeforeThat, true)]
    [InlineData(MarkedDiscovered, AfterThat, true)]
    [InlineData(MarkedDiscovered, BeforeThat, false)]
    public async Task An_earlier_word_the_vocabulary_does_not_hold_is_reported_only_until_the_site_is_marked_discovered(
        string? siteMarkedDiscoveredAt, string? sourceAnsweredAt, bool reported)
    {
        var model = new Model
        {
            WordOnTheSpring = "torrential", SiteMarkedDiscoveredAt = siteMarkedDiscoveredAt, SourceAnsweredAt = sourceAnsweredAt,
        };

        var answer = await ResolveWordsAsync(model);

        ResultOf(answer).Should().Be("success");
        WordsOn(answer, "unknownWords").Should().Equal(reported ? ["torrential"] : []);
    }

    [Fact]
    public async Task The_step_declares_the_site_on_a_port_it_does_not_require()
    {
        await using var factory = new ForageWebApplicationFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();

        var manifest = await client.GetFromJsonAsync<JsonElement>("/manifest/resolveWords");

        var site = manifest.GetProperty("ports").EnumerateArray()
            .Should().ContainSingle(port => port.GetProperty("portName").GetString() == "site").Subject;
        site.GetProperty("direction").GetString().Should().Be("in");
        site.GetProperty("required").GetBoolean().Should().BeFalse();
    }
}
