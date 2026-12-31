using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Web;
using FluentAssertions;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Services;
using vos.Service.Forage.Tests.Helpers;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Forage.Tests;

public class EarlierSiteStepTests
{
    private const string New = "WillowBend";
    private const string Earlier = "AlderMeadow";
    private const string Third = "OakHollow";
    private const string RiverRecord = "RiverRecord";
    private const string FlowRecord = "FlowRecord";
    private const string HazardPortal = "HazardPortal";
    private const string FloodCode = "FL";

    private static readonly int LastYear = DateTime.UtcNow.Year - 1;
    private static readonly DateTime Now = DateTime.UtcNow;

    private sealed class Model
    {
        public ModelBuilder Things { get; } = new();
        public Dictionary<Guid, DateTime> RecordsMadeAt { get; } = new();
        public DateTime NewSiteBeganAt { get; set; } = Now;
        public HttpStatusCode SearchAnswers { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode FragmentAnswers { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode ChangesAnswer { get; set; } = HttpStatusCode.OK;
        public Guid? ThingWhoseReadIsNotAnswered { get; set; }

        public ConcurrentBag<Guid> RecordsWritten { get; } = new();
        public ConcurrentQueue<(string Path, string Body)> Writes { get; } = new();
        public HashSet<Guid> EarlierSites { get; } = [];
        public ConcurrentQueue<List<Guid>> GroupsRead { get; } = new();

        public Guid this[string name] => Things.Id(name);

        public HttpResponseMessage Route(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? string.Empty;
            if (path == "/api/snapshots") return Snapshot(JsonDocument.Parse(body).RootElement);
            if (path == "/api/things") return SitesWithTheNamedValuesAlone(HttpUtility.ParseQueryString(request.RequestUri.Query));
            if (path == "/api/temporal/changes") return Changes(JsonDocument.Parse(body).RootElement);
            if (request.Method == HttpMethod.Post) Writes.Enqueue((path, body));
            if (path == "/api/model/fragment")
            {
                if (FragmentAnswers != HttpStatusCode.OK) return new HttpResponseMessage(FragmentAnswers) { Content = new StringContent("no") };
                if (JsonDocument.Parse(body).RootElement.TryGetProperty("things", out var records))
                    foreach (var record in records.EnumerateArray()) RecordsWritten.Add(record.GetProperty("id").GetGuid());
                return Json("{}");
            }
            return path.EndsWith("/facts", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("""{"sequenceNumber":1}""", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        // A read of the relationships into Places answers those from sites alone; every other one answers the whole model.
        private HttpResponseMessage Snapshot(JsonElement selector)
        {
            var whole = Things.Build();
            var asked = selector.TryGetProperty("ids", out var ids) && ids.ValueKind == JsonValueKind.Array
                ? ids.EnumerateArray().Select(id => id.GetGuid()).ToHashSet()
                : [];
            if (ThingWhoseReadIsNotAnswered is { } unread && asked.Contains(unread)) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (selector.TryGetProperty("relationships", out var rules) && rules.ValueKind == JsonValueKind.Array
                && rules.EnumerateArray().Any(rule => rule.GetProperty("direction").GetString() == "incoming"))
            {
                if (SearchAnswers != HttpStatusCode.OK) return new HttpResponseMessage(SearchAnswers) { Content = new StringContent("no") };
                rules.EnumerateArray().Should().ContainSingle().Which.GetProperty("farEndRole").GetGuid().Should().Be(LandIntakeRoles.Site.Id);
                whole = whole with
                {
                    Things = [.. whole.Things.Where(thing => asked.Contains(thing.Id))],
                    Relationships =
                    [
                        .. whole.Relationships.Where(edge =>
                            edge.PredicateId == this[CoverageWords.IsIn] && asked.Contains(edge.TargetId) && IsASite(whole, edge.SubjectId)),
                    ],
                };
            }
            else if (asked.Where(EarlierSites.Contains).ToList() is { Count: > 0 } sites)
                GroupsRead.Enqueue(sites);
            return Json(JsonSerializer.Serialize(new SnapshotReadResult(0, whole), JsonSerializerOptions.Web));
        }

        private bool IsASite(SnapshotDocument whole, Guid thing) =>
            whole.Relationships.Any(edge => edge.SubjectId == thing && edge.PredicateId == this["is"] && edge.TargetId == this["Site"]);

        private HttpResponseMessage SitesWithTheNamedValuesAlone(NameValueCollection asked)
        {
            if (SearchAnswers != HttpStatusCode.OK) return new HttpResponseMessage(SearchAnswers) { Content = new StringContent("no") };
            asked["type"].Should().Be(this["Site"].ToString());
            asked["limit"].Should().BeNull("a limit would leave out a site that holds the answer");
            var named = asked["properties"]!.Split(',').ToHashSet();
            var whole = Things.Build();
            return Json(JsonSerializer.Serialize(
                whole.Things
                    .Where(thing => IsASite(whole, thing.Id)
                        && (asked["propertyName"] is not { } name
                            || StatedValues.Of(whole, thing.Id).GetValueOrDefault(name) == asked["propertyValue"]))
                    .Select(thing => new
                    {
                        thing.Id, thing.Name, thing.IsArchetype,
                        Properties = thing.Properties.Where(property => named.Contains(property.Key)).ToDictionary(),
                    }),
                JsonSerializerOptions.Web));
        }

        private HttpResponseMessage Changes(JsonElement asked)
        {
            if (ChangesAnswer != HttpStatusCode.OK) return new HttpResponseMessage(ChangesAnswer);
            asked.GetProperty("since").GetDateTime().Should().BeBefore(Now.AddYears(-1),
                "without a start the engine leaves out what a record was made with");
            return Json(JsonSerializer.Serialize(new
            {
                More = false,
                Changes = asked.GetProperty("things").EnumerateArray().Select(thing => thing.GetGuid()).Select(record => new
                {
                    At = RecordsMadeAt.GetValueOrDefault(record, NewSiteBeganAt),
                    ThingId = record,
                    ThingName = "record",
                    Relationship = new { PredicateId = this[CoverageWords.AppliesTo], TargetId = Guid.NewGuid(), TargetName = "site", Withdrawn = false },
                }),
            }));
        }
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static Model ModelWithTheNewSite()
    {
        var model = new Model();
        var things = model.Things;
        foreach (var (role, word) in CoverageWords.Bindings) things.Bound(role, word);
        things.Bound(LandIntakeRoles.ProvidedVariable, "provides")
            .Bound(LandIntakeRoles.YearsComparedBy, "yearsComparedBy")
            .Bound(LandIntakeRoles.SharedWhereEqual, "sharedWhereEqual")
            .Bound(LandIntakeRoles.Observed, "observed")
            .Bound(LandIntakeRoles.Site, "Site").Archetype("Site")
            .Bound(LandIntakeRoles.PlaceArchetype, "Place").Archetype("Place")
            .Bound(LandIntakeRoles.SourceCoverage, "SourceCoverage").Archetype("SourceCoverage")
            .Archetype("Assessment")
            .Relate("Earth", "is", "Place");

        Source(things, RiverRecord, "https://river.test/?lat={latitude}&lon={longitude}&from={startDate}&to={endDate}&v={variables}", "level", "depth");
        Source(things, FlowRecord, "https://flow.test/?lat={latitude}&lon={longitude}&from={startDate}&to={endDate}&v={variables}", "flow");
        Source(things, HazardPortal, "https://hazard.test/{divisionCode}/{hazardCode}.json");
        things.Stating(RiverRecord, "historyYears", 2).Stating(RiverRecord, "yearsPerSlice", 1).Stating(RiverRecord, "firstSharedYear", 2017)
            .Stating(FlowRecord, "historyYears", 2).Stating(FlowRecord, "yearsPerSlice", 2)
            .Stating(RiverRecord, "daysUntilYearCounts", 0).Stating(FlowRecord, "daysUntilYearCounts", 0)
            .Relate(RiverRecord, "yearsComparedBy", "flow")
            .Relate(HazardPortal, CoverageWords.ResolvesOnto, "Assessment");
        foreach (var figure in new[] { "squareLatitude", "squareLongitude", "squareHeight" })
        {
            Provides(things, FlowRecord, figure, askedFor: false);
            things.Relate(RiverRecord, "sharedWhereEqual", figure);
        }
        Provides(things, FlowRecord, "utcOffsetSeconds", askedFor: false);
        Provides(things, HazardPortal, "hazardLevel", askedFor: false);

        Site(model, New, latitude: 46.9, division: "24889");
        return model;
    }

    private static void Source(ModelBuilder things, string name, string address, params string[] asksFor)
    {
        things.Relate(name, CoverageWords.Covers, "Earth")
            .Relate(name, CoverageWords.ResolvedBy, name + "Endpoint")
            .Stating(name + "Endpoint", "url", address);
        foreach (var figure in asksFor) Provides(things, name, figure, askedFor: true);
    }

    private static void Provides(ModelBuilder things, string source, string figure, bool askedFor)
    {
        things.Relate(source, "provides", figure).Stating(figure, "propertyName", figure);
        if (askedFor) things.Stating(figure, "providerName", figure);
    }

    private static void Site(Model model, string name, double latitude, string? division, string hazardCode = FloodCode)
    {
        model.Things.Relate(name, "is", "Site").Relate(name, CoverageWords.IsIn, "Earth")
            .Stating(name, "latitude", latitude).Stating(name, "longitude", 20.5)
            .Relate(name, CoverageWords.Has, AssessmentOf(name)).Relate(AssessmentOf(name), "is", "Assessment")
            .Stating(AssessmentOf(name), "hazardCode", hazardCode);
        if (division is not null) model.Things.Stating(name, "divisionCode", division);
        if (name != New) model.EarlierSites.Add(model[name]);
    }

    private static string AssessmentOf(string site) => $"{site} flood assessment";

    private static void StandingInTheSquare(Model model, string site, double height = 83)
    {
        model.Things.Stating(site, "squareLatitude", 46.88).Stating(site, "squareLongitude", 20.52).Stating(site, "squareHeight", height)
            .Stating(site, "utcOffsetSeconds", 3600);
    }

    private enum Came { Resolved, UnderWay, Failed }

    private static Guid Recorded(Model model, string subject, string source, Came came, DateTime at)
    {
        var record = $"{subject} × {source}";
        model.Things.Relate(record, CoverageWords.AppliesTo, subject).Relate(record, CoverageWords.SourcedFrom, source);
        if (came == Came.Resolved) model.Things.Stating(record, "resolvedAt", at.ToString("O", CultureInfo.InvariantCulture));
        if (came == Came.Failed) model.Things.Stating(record, "failureReason", "503: away");
        model.RecordsMadeAt[model[record]] = at;
        return model[record];
    }

    private static async Task<JsonElement> StepAsync(Model model, string step, object inputs)
    {
        await using var factory = new ForageWebApplicationFactory();
        await factory.InitializeAsync();
        factory.HandlerCallback = model.Route;
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/handle", new
        {
            runId = Guid.NewGuid(), nodeId = Guid.NewGuid(), @params = new Dictionary<string, object> { ["step"] = step }, inputs,
        });
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<(List<JsonElement> Calls, List<JsonElement> Copies)> PlanAsync(Model model, object? compared = null)
    {
        var answer = await StepAsync(model, "planCalls", new { site = model[New], compared });
        answer.GetProperty("result").GetString().Should().Be("success", answer.GetRawText());
        var outputs = answer.GetProperty("outputs");
        return ([.. outputs.GetProperty("calls").EnumerateArray()], [.. outputs.GetProperty("copies").EnumerateArray()]);
    }

    private static List<JsonElement> From(IEnumerable<JsonElement> calls, string source) =>
        [.. calls.Where(call => call.GetProperty("source").GetString() == source)];

    private static List<JsonElement> CopiesFrom(IEnumerable<JsonElement> copies, string source) =>
        [.. copies.Where(copy => copy.GetProperty("call").GetProperty("source").GetString() == source)];

    private static bool Absent(JsonElement item, string field) =>
        !item.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null;

    private static string Midnight(int year, int offsetHours) =>
        new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(-offsetHours).ToString("O", CultureInfo.InvariantCulture);

    [Fact]
    public async Task A_hazard_answered_for_an_earlier_site_in_the_same_division_is_copied_from_its_assessment()
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: "24889");
        var record = Recorded(model, AssessmentOf(Earlier), HazardPortal, Came.Resolved, Now.AddDays(-3));

        var (calls, copies) = await PlanAsync(model);

        From(calls, HazardPortal).Should().BeEmpty();
        var copy = CopiesFrom(copies, HazardPortal).Should().ContainSingle().Subject;
        copy.GetProperty("copiedFrom").GetGuid().Should().Be(model[AssessmentOf(Earlier)]);
        copy.GetProperty("copiedTo").GetGuid().Should().Be(model[AssessmentOf(New)]);
        copy.GetProperty("properties").EnumerateArray().Select(name => name.GetString()).Should().Equal("hazardLevel");
        copy.GetProperty("answer").GetProperty("thingId").GetGuid().Should().Be(record);
        copy.GetProperty("answer").GetProperty("answeredIn").GetString().Should().Be("resolvedAt");
        copy.GetProperty("answer").GetProperty("failedIn").GetString().Should().Be("failureReason");
        Absent(copy, "from").Should().BeTrue("a hazard has no span of dates");
        Absent(copy, "whereEqual").Should().BeTrue();
    }

    [Theory]
    [InlineData("99999", FloodCode)]
    [InlineData("24889", "CY")]
    [InlineData(null, FloodCode)]
    public async Task A_hazard_an_earlier_site_was_asked_about_with_another_division_or_code_is_fetched(string? division, string hazardCode)
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division, hazardCode);
        Recorded(model, AssessmentOf(Earlier), HazardPortal, Came.Resolved, Now.AddDays(-3));

        var (calls, copies) = await PlanAsync(model);

        From(calls, HazardPortal).Should().ContainSingle();
        copies.Should().BeEmpty();
    }

    [Fact]
    public async Task A_hazard_is_copied_from_a_site_whose_Place_states_the_division()
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: null);
        model.Things.Relate("Meadowshire", "is", "Place").Relate("Meadowshire", CoverageWords.IsIn, "Earth")
            .Stating("Meadowshire", "divisionCode", "24889").Relate(Earlier, CoverageWords.IsIn, "Meadowshire");
        Recorded(model, AssessmentOf(Earlier), HazardPortal, Came.Resolved, Now.AddDays(-3));

        var (_, copies) = await PlanAsync(model);

        CopiesFrom(copies, HazardPortal).Should().ContainSingle()
            .Which.GetProperty("copiedFrom").GetGuid().Should().Be(model[AssessmentOf(Earlier)]);
    }

    [Fact]
    public async Task A_hazard_is_copied_from_a_site_in_a_Place_that_lies_within_the_one_stating_the_division()
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: null);
        model.Things.Relate("Meadowshire", "is", "Place").Relate("Meadowshire", CoverageWords.IsIn, "Earth")
            .Stating("Meadowshire", "divisionCode", "24889")
            .Relate("Lower Meadow", "is", "Place").Relate("Lower Meadow", CoverageWords.IsIn, "Meadowshire")
            .Relate(Earlier, CoverageWords.IsIn, "Lower Meadow");
        Recorded(model, AssessmentOf(Earlier), HazardPortal, Came.Resolved, Now.AddDays(-3));

        var (_, copies) = await PlanAsync(model);

        CopiesFrom(copies, HazardPortal).Should().ContainSingle()
            .Which.GetProperty("copiedFrom").GetGuid().Should().Be(model[AssessmentOf(Earlier)]);
    }

    [Fact]
    public async Task A_site_in_a_Place_stating_the_division_is_not_read_where_it_states_another_one_itself()
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: "99999");
        model.Things.Relate("Meadowshire", "is", "Place").Relate("Meadowshire", CoverageWords.IsIn, "Earth")
            .Stating("Meadowshire", "divisionCode", "24889").Relate(Earlier, CoverageWords.IsIn, "Meadowshire");

        await PlanAsync(model);

        model.GroupsRead.Should().BeEmpty();
    }

    [Fact]
    public async Task Every_year_of_an_earlier_site_at_the_same_position_is_copied_without_a_comparison_on_the_clock_it_is_stored_by()
    {
        var model = ModelWithTheNewSite();
        model.Things.Stating(RiverRecord, "firstSharedYear", LastYear + 1);
        Site(model, Earlier, latitude: 46.9, division: null);
        StandingInTheSquare(model, Earlier);
        Recorded(model, Earlier, RiverRecord, Came.Resolved, Now.AddDays(-3));

        var (calls, copies) = await PlanAsync(model);

        From(calls, RiverRecord).Should().BeEmpty();
        var years = CopiesFrom(copies, RiverRecord);
        years.Select(year => (Instant(year, "from"), Instant(year, "until"))).Should().Equal(
            (Midnight(LastYear - 1, 1), Midnight(LastYear, 1)), (Midnight(LastYear, 1), Midnight(LastYear + 1, 1)));
        years.Should().AllSatisfy(year =>
        {
            Absent(year, "whereEqual").Should().BeTrue();
            year.GetProperty("copiedFrom").GetGuid().Should().Be(model[Earlier]);
            year.GetProperty("properties").EnumerateArray().Select(name => name.GetString()).Should().BeEquivalentTo("level", "depth");
        });
    }

    [Fact]
    public async Task An_older_site_is_copied_from_where_the_latest_does_not_say_on_which_clock_its_readings_are_stored()
    {
        var model = ModelWithTheNewSite();
        foreach (var (site, daysAgo) in new[] { (Earlier, 9), (Third, 2) })
        {
            Site(model, site, latitude: 46.9, division: null);
            Recorded(model, site, RiverRecord, Came.Resolved, Now.AddDays(-daysAgo));
        }
        model.Things.Stating(Earlier, "utcOffsetSeconds", 3600);

        var (_, copies) = await PlanAsync(model);

        CopiesFrom(copies, RiverRecord).Should().HaveCount(2)
            .And.AllSatisfy(year => year.GetProperty("copiedFrom").GetGuid().Should().Be(model[Earlier]));
    }

    private static string Instant(JsonElement copy, string field) =>
        copy.GetProperty(field).GetDateTime().ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    [Fact]
    public async Task What_a_source_states_beside_its_series_is_copied_whole_with_its_first_span_alone()
    {
        var model = ModelWithTheNewSite();
        model.Things.Stating(FlowRecord, "yearsPerSlice", 1);
        Site(model, Earlier, latitude: 46.9, division: null);
        StandingInTheSquare(model, Earlier);
        Recorded(model, Earlier, FlowRecord, Came.Resolved, Now.AddDays(-3));

        var (_, copies) = await PlanAsync(model);

        var years = CopiesFrom(copies, FlowRecord);
        years.Should().HaveCount(2);
        years.Should().AllSatisfy(year => year.GetProperty("properties").EnumerateArray().Select(name => name.GetString()).Should().Equal("flow"));
        years[0].GetProperty("propertiesCopiedWhole").EnumerateArray().Select(name => name.GetString())
            .Should().BeEquivalentTo("squareLatitude", "squareLongitude", "squareHeight", "utcOffsetSeconds");
        years[1].GetProperty("propertiesCopiedWhole").GetArrayLength().Should().Be(0);
    }

    [Theory]
    [InlineData(false, "the last run had no answer for the call, as when the copying service cannot be reached")]
    [InlineData(true, "one year of the last run failed after a later one was copied")]
    public async Task A_call_the_last_run_left_unanswered_is_planned_whole_again_on_its_record(bool saysItFailed, string because)
    {
        var model = ModelWithTheNewSite();
        model.Things.Stating(FlowRecord, "yearsPerSlice", 1);
        Site(model, Earlier, latitude: 46.9, division: null);
        StandingInTheSquare(model, Earlier);
        Recorded(model, Earlier, FlowRecord, Came.Resolved, Now.AddDays(-3));
        var ownRecord = Recorded(model, New, FlowRecord, saysItFailed ? Came.Failed : Came.UnderWay, Now.AddMinutes(-20));

        var (_, copies) = await PlanAsync(model);

        var years = CopiesFrom(copies, FlowRecord);
        years.Should().HaveCount(2, because).And.AllSatisfy(year =>
            year.GetProperty("call").GetProperty("recordId").GetGuid().Should().Be(ownRecord));
        years[0].GetProperty("propertiesCopiedWhole").EnumerateArray().Select(name => name.GetString())
            .Should().BeEquivalentTo(["squareLatitude", "squareLongitude", "squareHeight", "utcOffsetSeconds"], because);
    }

    [Fact]
    public async Task A_year_of_an_earlier_site_in_the_same_square_at_the_same_height_is_copied_where_the_compared_series_is_equal()
    {
        var model = ModelWithTheNewSite();
        StandingInTheSquare(model, New);
        Site(model, Earlier, latitude: 46.904, division: null);
        StandingInTheSquare(model, Earlier);
        var record = Recorded(model, Earlier, RiverRecord, Came.Resolved, Now.AddDays(-3));

        var (calls, copies) = await PlanAsync(model);

        From(calls, RiverRecord).Should().BeEmpty();
        var years = CopiesFrom(copies, RiverRecord);
        years.Should().HaveCount(2);
        years.Should().AllSatisfy(year =>
        {
            year.GetProperty("whereEqual").GetString().Should().Be("flow");
            year.GetProperty("answer").GetProperty("thingId").GetGuid().Should().Be(record);
        });
    }

    [Fact]
    public async Task A_year_before_the_first_one_a_source_shares_is_fetched_and_the_later_one_copied()
    {
        var model = ModelWithTheNewSite();
        model.Things.Stating(RiverRecord, "firstSharedYear", LastYear);
        StandingInTheSquare(model, New);
        Site(model, Earlier, latitude: 46.904, division: null);
        StandingInTheSquare(model, Earlier);
        Recorded(model, Earlier, RiverRecord, Came.Resolved, Now.AddDays(-3));

        var (calls, copies) = await PlanAsync(model);

        From(calls, RiverRecord).Should().ContainSingle()
            .Which.GetProperty("addressParameters").GetProperty("startDate").GetString().Should().Be($"{LastYear - 1}-01-01");
        CopiesFrom(copies, RiverRecord).Should().ContainSingle()
            .Which.GetProperty("call").GetProperty("addressParameters").GetProperty("startDate").GetString().Should().Be($"{LastYear}-01-01");
    }

    [Fact]
    public async Task An_earlier_site_in_the_same_square_at_another_height_is_not_copied_from()
    {
        var model = ModelWithTheNewSite();
        StandingInTheSquare(model, New);
        Site(model, Earlier, latitude: 46.904, division: null);
        StandingInTheSquare(model, Earlier, height: 84);
        Recorded(model, Earlier, RiverRecord, Came.Resolved, Now.AddDays(-3));

        var (calls, copies) = await PlanAsync(model);

        From(calls, RiverRecord).Should().HaveCount(2);
        copies.Should().BeEmpty();
        model.GroupsRead.Should().BeEmpty("the values it states already rule it out");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_square_is_taken_from_the_comparison_the_run_just_fetched_and_that_source_is_not_planned_again(bool writtenAsText)
    {
        object Written(double figure) => writtenAsText ? figure.ToString(CultureInfo.InvariantCulture) : figure;
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 46.904, division: null);
        StandingInTheSquare(model, Earlier);
        Recorded(model, Earlier, RiverRecord, Came.Resolved, Now.AddDays(-3));
        var fetched = new
        {
            call = new
            {
                endpointName = FlowRecord + "Endpoint", subjectId = model[New], addressParameters = new { }, sourceId = model[FlowRecord],
                source = FlowRecord, subject = New, recordId = (Guid?)null, attempts = 0,
            },
            written = new
            {
                squareLatitude = Written(46.88), squareLongitude = Written(20.52), squareHeight = Written(83.0), utcOffsetSeconds = Written(3600),
            },
        };

        var (calls, copies) = await PlanAsync(model, new { resolved = new[] { fetched }, unresolved = (object?)null });

        From(calls, FlowRecord).Should().BeEmpty();
        CopiesFrom(copies, RiverRecord).Should().HaveCount(2);
        model.RecordsWritten.Should().Contain(CoverageLedger.RecordIdentifierFor(model[New], model[FlowRecord]),
            "Record results writes what the comparison came to on it");
    }

    [Fact]
    public async Task The_latest_answered_site_is_copied_from_before_an_older_one_and_before_one_under_way()
    {
        var model = ModelWithTheNewSite();
        foreach (var (site, came, daysAgo) in new[] { (Earlier, Came.Resolved, 9), (Third, Came.Resolved, 2), ("ReedFen", Came.UnderWay, 0) })
        {
            Site(model, site, latitude: 47.2, division: "24889");
            Recorded(model, AssessmentOf(site), HazardPortal, came, Now.AddDays(-daysAgo).AddMinutes(-5));
        }

        var (_, copies) = await PlanAsync(model);

        CopiesFrom(copies, HazardPortal).Should().ContainSingle()
            .Which.GetProperty("copiedFrom").GetGuid().Should().Be(model[AssessmentOf(Third)]);
    }

    private static void DiscoveredSitesInTheDivision(Model model, int count, Func<int, string> hazardCodeOf)
    {
        for (var daysAgo = 1; daysAgo <= count; daysAgo++)
        {
            var site = DiscoveredSite(daysAgo);
            Site(model, site, latitude: 47.2, division: "24889", hazardCodeOf(daysAgo));
            model.Things.Stating(site, "coverageMatchedAt", Now.AddDays(-daysAgo).ToString("O", CultureInfo.InvariantCulture));
            Recorded(model, AssessmentOf(site), HazardPortal, Came.Resolved, Now.AddDays(-daysAgo));
        }
    }

    private static string DiscoveredSite(int daysAgo) => $"Site discovered {daysAgo} days ago";

    [Fact]
    public async Task An_answer_only_the_oldest_of_more_sites_than_one_group_holds_is_copied()
    {
        var model = ModelWithTheNewSite();
        const int oldest = EarlierSiteSearch.SitesReadTogether * 2 + 1;
        DiscoveredSitesInTheDivision(model, oldest, daysAgo => daysAgo == oldest ? FloodCode : "CY");

        var (calls, copies) = await PlanAsync(model);

        From(calls, HazardPortal).Should().BeEmpty();
        CopiesFrom(copies, HazardPortal).Should().ContainSingle()
            .Which.GetProperty("copiedFrom").GetGuid().Should().Be(model[AssessmentOf(DiscoveredSite(oldest))]);
        model.GroupsRead.Should().HaveCount(3);
    }

    [Fact]
    public async Task No_further_group_is_read_once_the_most_recently_discovered_sites_answer_every_call()
    {
        var model = ModelWithTheNewSite();
        DiscoveredSitesInTheDivision(model, EarlierSiteSearch.SitesReadTogether * 2 + 1, _ => FloodCode);

        var (_, copies) = await PlanAsync(model);

        CopiesFrom(copies, HazardPortal).Should().ContainSingle();
        model.GroupsRead.Should().ContainSingle().Which.Should().BeEquivalentTo(
            Enumerable.Range(1, EarlierSiteSearch.SitesReadTogether).Select(daysAgo => model[DiscoveredSite(daysAgo)]));
    }

    [Fact]
    public async Task An_older_site_at_the_same_position_is_copied_from_before_a_newer_one_in_the_square()
    {
        var model = ModelWithTheNewSite();
        StandingInTheSquare(model, New);
        const int oldest = EarlierSiteSearch.SitesReadTogether + 1;
        for (var daysAgo = 1; daysAgo <= oldest; daysAgo++)
        {
            var site = DiscoveredSite(daysAgo);
            Site(model, site, latitude: daysAgo == oldest ? 46.9 : 46.904, division: null);
            StandingInTheSquare(model, site);
            model.Things.Stating(site, "coverageMatchedAt", Now.AddDays(-daysAgo).ToString("O", CultureInfo.InvariantCulture));
            Recorded(model, site, RiverRecord, Came.Resolved, Now.AddDays(-daysAgo));
        }

        var (_, copies) = await PlanAsync(model);

        CopiesFrom(copies, RiverRecord).Should().HaveCount(2).And.AllSatisfy(year =>
        {
            year.GetProperty("copiedFrom").GetGuid().Should().Be(model[DiscoveredSite(oldest)]);
            Absent(year, "whereEqual").Should().BeTrue("no comparison can fail at the same position");
        });
    }

    [Theory]
    [InlineData(-5, true, "it began first")]
    [InlineData(5, false, "the new site began first")]
    [InlineData(-181, false, "it began so long ago that waiting for it has ended")]
    public async Task A_site_under_way_is_waited_for_only_where_it_began_first(int minutesFromTheNewSite, bool waitedFor, string because)
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: "24889");
        Recorded(model, AssessmentOf(Earlier), HazardPortal, Came.UnderWay, Now.AddMinutes(minutesFromTheNewSite));

        var (calls, copies) = await PlanAsync(model);

        CopiesFrom(copies, HazardPortal).Count.Should().Be(waitedFor ? 1 : 0, because);
        From(calls, HazardPortal).Count.Should().Be(waitedFor ? 0 : 1, because);
    }

    [Fact]
    public async Task Of_two_sites_begun_at_the_same_instant_only_the_one_with_the_larger_identifier_waits()
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: "24889");
        Recorded(model, AssessmentOf(Earlier), HazardPortal, Came.UnderWay, Now);

        var (_, copies) = await PlanAsync(model);

        CopiesFrom(copies, HazardPortal).Count.Should().Be(model[Earlier].CompareTo(model[New]) < 0 ? 1 : 0);
    }

    [Fact]
    public async Task A_site_whose_call_failed_is_not_waited_for()
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: "24889");
        Recorded(model, AssessmentOf(Earlier), HazardPortal, Came.Failed, Now.AddMinutes(-5));

        var (calls, copies) = await PlanAsync(model);

        From(calls, HazardPortal).Should().ContainSingle();
        copies.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_search_that_is_refused_or_not_answered_is_a_failure_that_may_be_tried_again(HttpStatusCode answered)
    {
        var model = ModelWithTheNewSite();
        model.SearchAnswers = answered;

        var answer = await StepAsync(model, "planCalls", new { site = model[New] });

        answer.GetProperty("result").GetString().Should().Be("fail");
        answer.TryGetProperty("retry", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Not_learning_which_of_two_sites_under_way_began_first_is_a_failure_that_may_be_tried_again()
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: "24889");
        Recorded(model, AssessmentOf(Earlier), HazardPortal, Came.UnderWay, Now.AddMinutes(-5));
        model.ChangesAnswer = HttpStatusCode.ServiceUnavailable;

        var answer = await StepAsync(model, "planCalls", new { site = model[New] });

        answer.GetProperty("result").GetString().Should().Be("fail");
        Absent(answer, "retry").Should().BeFalse();
    }

    private static async Task<List<string?>> PlannedComparisonsAsync(Model model)
    {
        var answer = await StepAsync(model, "planComparisons", new { site = model[New] });
        answer.GetProperty("result").GetString().Should().Be("success", answer.GetRawText());
        return [.. answer.GetProperty("outputs").GetProperty("calls").EnumerateArray().Select(call => call.GetProperty("source").GetString())];
    }

    [Fact]
    public async Task Plan_comparisons_plans_the_source_of_the_compared_series_alone_and_writes_no_record()
    {
        var model = ModelWithTheNewSite();

        (await PlannedComparisonsAsync(model)).Should().Equal(FlowRecord);

        model.Writes.Should().BeEmpty("a site's records are written together, after its square is known");
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task Plan_comparisons_leaves_out_what_a_site_at_the_same_position_has_already_been_answered(bool answered, int planned)
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 46.9, division: null);
        StandingInTheSquare(model, Earlier);
        Recorded(model, Earlier, FlowRecord, answered ? Came.Resolved : Came.UnderWay, Now.AddMinutes(-5));

        (await PlannedComparisonsAsync(model)).Should().HaveCount(planned);
    }

    private static readonly Guid RecordOfTheCopiedCall = Guid.NewGuid();

    private static Model ModelWithAnEarlierHazard()
    {
        var model = ModelWithTheNewSite();
        Site(model, Earlier, latitude: 47.2, division: "24889");
        var endpoint = HazardPortal + "Endpoint";
        model.Things.Relate(endpoint, "observed", AssessmentOf(Earlier)).Relate(endpoint, "observed", "RiverAuthority")
            .Relate(AssessmentOf(Earlier), "reportedBy", "RiverAuthority").Relate(AssessmentOf(Earlier), "assesses", "Flood");
        return model;
    }

    private static Task<JsonElement> RecordTheCopiedHazardAsync(Model model, string source = HazardPortal)
    {
        var copied = new
        {
            call = new
            {
                endpointName = source + "Endpoint", subjectId = model[AssessmentOf(New)], addressParameters = new { }, sourceId = model[source],
                source, subject = AssessmentOf(New), recordId = RecordOfTheCopiedCall, attempts = 0,
            },
            copiedFrom = model[AssessmentOf(Earlier)],
            answeredAt = "2026-03-01T09:00:00Z",
            written = new { hazardLevel = "High" },
        };
        return StepAsync(model, "recordResults", new { resolved = new { copied = new[] { copied } } });
    }

    private static bool IsMarkedAnswered(Model model) =>
        model.Writes.Any(write => write.Path == $"/api/things/{RecordOfTheCopiedCall}/properties/resolvedAt/facts");

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    public async Task A_copied_call_whose_relationships_are_not_written_is_not_marked_answered(HttpStatusCode answered, bool mayBeTriedAgain)
    {
        var model = ModelWithAnEarlierHazard();
        model.FragmentAnswers = answered;

        var answer = await RecordTheCopiedHazardAsync(model);

        answer.GetProperty("result").GetString().Should().Be("fail");
        Absent(answer, "retry").Should().Be(!mayBeTriedAgain);
        IsMarkedAnswered(model).Should().BeFalse("a call marked answered is never planned again");
    }

    [Fact]
    public async Task Nothing_is_written_where_the_relationships_of_the_earlier_answer_cannot_be_read()
    {
        var model = ModelWithAnEarlierHazard();
        model.ThingWhoseReadIsNotAnswered = model[AssessmentOf(Earlier)];

        var answer = await RecordTheCopiedHazardAsync(model);

        answer.GetProperty("result").GetString().Should().Be("fail");
        Absent(answer, "retry").Should().BeFalse();
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_copied_call_of_a_source_no_endpoint_answers_for_is_marked_answered_without_a_relationship()
    {
        const string retired = "RetiredPortal";
        var model = ModelWithAnEarlierHazard();
        model.Things.Relate(retired, CoverageWords.Covers, "Earth");

        var answer = await RecordTheCopiedHazardAsync(model, retired);

        answer.GetProperty("result").GetString().Should().Be("success", answer.GetRawText());
        model.Writes.Should().NotContain(write => write.Path == "/api/model/fragment");
        IsMarkedAnswered(model).Should().BeTrue();
    }

    [Fact]
    public async Task A_copied_call_is_recorded_with_the_relationships_a_fetch_would_have_written_before_it_is_marked_answered()
    {
        var model = ModelWithAnEarlierHazard();
        var endpoint = HazardPortal + "Endpoint";

        var answer = await RecordTheCopiedHazardAsync(model);

        answer.GetProperty("result").GetString().Should().Be("success", answer.GetRawText());
        var writes = model.Writes.ToList();
        writes[0].Path.Should().Be("/api/model/fragment");
        JsonDocument.Parse(writes[0].Body).RootElement.GetProperty("relationships").EnumerateArray()
            .Select(edge => (edge.GetProperty("subject").GetGuid(), edge.GetProperty("predicate").GetGuid(), edge.GetProperty("target").GetGuid()))
            .Should().BeEquivalentTo(new[]
            {
                (model[endpoint], model["observed"], model[AssessmentOf(New)]),
                (model[AssessmentOf(New)], model["reportedBy"], model["RiverAuthority"]),
            });
        IsMarkedAnswered(model).Should().BeTrue();
    }
}
