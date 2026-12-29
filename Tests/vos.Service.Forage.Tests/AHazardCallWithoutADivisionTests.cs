using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Services;
using vos.Service.Shared.Roles;
using Xunit;
using static vos.Service.Forage.Tests.ModelSnapshotStub;

namespace vos.Service.Forage.Tests;

public class AHazardCallWithoutADivisionTests
{
    private const string AreaNameEndpoint = "AreaNameAtPosition";
    private const string SearchEndpoint = "HazardDivisionSearch";
    private const string InPortugal = """{"address": {"county": "Santarem", "country": "Portugal"}}""";
    private const string DivisionOfSantarem = """{"data": [{"code": 24889, "admin0": "Portugal", "admin1": "Santarem", "admin2": "Santarem"}]}""";
    private const string NoDivision = """{"data": []}""";

    private sealed class Model
    {
        private static readonly Edge[] Edges =
        [
            new("WillowBend", "is", "Site"),
            new("WillowBend", CoverageWords.IsIn, "Earth"),
            new("WillowBend", CoverageWords.Has, "flood assessment"),
            new("flood assessment", "is", "Assessment"),
            new("HazardPortal", CoverageWords.Covers, "Earth"),
            new("HazardPortal", CoverageWords.ResolvedBy, "HazardGrading"),
            new("HazardPortal", CoverageWords.ResolvesOnto, "Assessment"),
            new("OpenMeteo", CoverageWords.Covers, "Earth"),
            new("OpenMeteo", CoverageWords.ResolvedBy, "OpenMeteoEndpoint"),
        ];

        private static readonly Archetype[] Archetypes =
        [
            new("Site", BoundBy: CoveringSourceResolver.SiteRole), new("Assessment"),
            new("SourceCoverage", BoundBy: CoveringSourceResolver.SourceCoverageRole),
        ];

        private static readonly Binding[] Bindings =
        [
            .. CoverageWords.Bindings.Select(binding => new Binding(binding.Role, binding.Word)),
            new Binding(CoveringSourceResolver.AreaNameLookupRole, AreaNameEndpoint),
            new Binding(CoveringSourceResolver.HazardDivisionLookupRole, SearchEndpoint),
        ];

        private static readonly Carrying[] Registrations =
        [
            new("HazardGrading", "url", "\"https://example.test/report/{hazardPortalDivision}/FL\""),
            new("OpenMeteoEndpoint", "url", "\"https://example.test/forecast?latitude={latitude}\""),
            new(AreaNameEndpoint, "url", "\"https://example.test/reverse?lat={latitude}&lon={longitude}\""),
            new(SearchEndpoint, "url", "\"https://example.test/administrativedivision?q={areaName}\""),
            new(SearchEndpoint, "divisionCodeProperty", "\"hazardPortalDivision\""),
            new(SearchEndpoint, "divisionNameProperty", "\"hazardPortalDivisionName\""),
        ];

        private readonly Dictionary<string, Guid> _ids =
            new[] { "WillowBend", "is", "SourceCoverage" }
                .Concat(Edges.SelectMany(edge => new[] { edge.Subject, edge.Predicate, edge.Target }))
                .Concat(Bindings.Select(binding => binding.Thing))
                .Distinct().ToDictionary(name => name, _ => Guid.NewGuid(), StringComparer.Ordinal);

        public Func<HttpResponseMessage> Search { get; init; } = () => Json(DivisionOfSantarem);
        public ConcurrentQueue<(Guid Thing, string Property, string? Value)> Facts { get; } = new();

        public Guid this[string name] => _ids[name];
        public Guid HazardCoverage => CoverageLedger.RecordIdentifierFor(this["flood assessment"], this["HazardPortal"]);

        public string? OnTheHazardCoverage(string property) =>
            Facts.Where(fact => fact.Thing == HazardCoverage && fact.Property == property).Select(fact => fact.Value).LastOrDefault();

        public HttpResponseMessage Route(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
            if (path == "/api/endpoints/tributary")
                return body.Contains(AreaNameEndpoint, StringComparison.Ordinal) ? Json(InPortugal) : Search();
            if (path == "/api/model/fragment") return Json("{}");
            if (path.EndsWith("/facts", StringComparison.Ordinal))
            {
                var parts = path.Split('/');
                Facts.Enqueue((Guid.Parse(parts[3]), parts[5], JsonDocument.Parse(body).RootElement.GetProperty("value").ToString()));
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = Json("""{"sequenceNumber":1}""").Content };
            }
            return RouteSnapshotRead(request, _ids, Edges,
                    new Dictionary<string, string> { ["latitude"] = "39.5012", ["longitude"] = "-8.4137" }, Archetypes, Registrations, Bindings)
                ?? new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<JsonElement> OutputsAsync(HttpClient client, string step, object inputs)
    {
        var response = await client.PostAsJsonAsync("/handle", new { runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), @params = new { step }, inputs });
        var answer = await response.Content.ReadFromJsonAsync<JsonElement>();
        answer.GetProperty("result").GetString().Should().Be("success");
        return answer.GetProperty("outputs");
    }

    private static async Task<IReadOnlyList<string?>> EndpointsPlannedAsync(Model model, bool withTheAddress = true)
    {
        await using var factory = new ForageWebApplicationFactory();
        await factory.InitializeAsync();
        factory.HandlerCallback = model.Route;
        using var client = factory.CreateClient();
        var site = model["WillowBend"];

        var address = (await OutputsAsync(client, "resolveRegion", new { site })).GetProperty("address");
        var planned = await OutputsAsync(client, "planCalls", withTheAddress ? new { site, address } : new { site });
        return [.. planned.GetProperty("calls").EnumerateArray().Select(call => call.GetProperty("endpointName").GetString())];
    }

    [Fact]
    public async Task Is_not_made_after_a_refused_search_and_its_coverage_stays_outstanding_with_what_the_search_was_answered()
    {
        var model = new Model { Search = () => new HttpResponseMessage(HttpStatusCode.NotFound) };

        var planned = await EndpointsPlannedAsync(model);

        planned.Should().Equal("OpenMeteoEndpoint");
        model.OnTheHazardCoverage("failureReason").Should().Be(
            "Not asked, because the site has no division. HazardDivisionSearch was answered 404.");
        model.OnTheHazardCoverage("attempts").Should().Be("1");
        model.OnTheHazardCoverage("lastAttemptAt").Should().NotBeNull();
        model.OnTheHazardCoverage("resolvedAt").Should().BeNull("a refused search is tried again");
    }

    [Fact]
    public async Task Is_not_made_after_a_search_whose_answer_cannot_be_read_and_its_coverage_stays_outstanding()
    {
        var model = new Model { Search = () => Json("""{"detail": "maintenance"}""") };

        var planned = await EndpointsPlannedAsync(model);

        planned.Should().Equal("OpenMeteoEndpoint");
        model.OnTheHazardCoverage("failureReason").Should().Contain("HazardDivisionSearch gave an answer that cannot be read as a list of divisions");
        model.OnTheHazardCoverage("resolvedAt").Should().BeNull();
    }

    [Fact]
    public async Task Counts_as_answered_where_the_search_was_answered_and_no_division_matched()
    {
        var model = new Model { Search = () => Json(NoDivision) };

        var planned = await EndpointsPlannedAsync(model);

        planned.Should().Equal("OpenMeteoEndpoint");
        model.OnTheHazardCoverage("resolvedAt").Should().NotBeNull("asking again would be answered the same");
        model.OnTheHazardCoverage("failureReason").Should().Contain("no single division").And.Contain("Santarem").And.Contain("Portugal");
        model.Facts.Where(fact => fact.Thing == model.HazardCoverage).Select(fact => fact.Property)
            .Should().ContainInOrder("failureReason", "resolvedAt");
        model.Facts.Should().NotContain(fact => fact.Thing == model["flood assessment"]);
    }

    [Fact]
    public async Task Is_not_made_where_the_drawing_hands_no_address_on_and_its_coverage_says_that_no_reason_was_given()
    {
        var model = new Model { Search = () => Json(NoDivision) };

        var planned = await EndpointsPlannedAsync(model, withTheAddress: false);

        planned.Should().Equal("OpenMeteoEndpoint");
        model.OnTheHazardCoverage("failureReason").Should().Be(
            "Not asked, because the site has no division. Resolve region handed on no reason.");
        model.OnTheHazardCoverage("resolvedAt").Should().BeNull();
    }

    [Fact]
    public async Task Becomes_a_planned_call_once_the_search_finds_the_division()
    {
        var model = new Model();

        var planned = await EndpointsPlannedAsync(model);

        planned.Should().BeEquivalentTo("OpenMeteoEndpoint", "HazardGrading");
        model.Facts.Should().NotContain(fact => fact.Thing == model.HazardCoverage);
    }
}
