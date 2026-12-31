using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;
using RefusalCode = vos.Service.Intake.Models.RefusalCode;

namespace vos.Service.Intake.Tests;

public class StudySourcesTests
{
    private static readonly string ThisAddress = BrokerSnapshot.AddressOn("Willow Bend");
    private static readonly Guid LeastFlow = Named("RunoffClass shareOfLargestFlowAtLeast");
    private static readonly Guid LeastHollow = Named("RunoffClass hollowAtLeastMetres");

    private static string Words(string english, string german) => JsonSerializer.Serialize(new { en = english, de = german });

    private static StudyChangeModel Register()
    {
        var model = new StudyChangeModel();
        foreach (var (role, predicate) in ((Role, string)[])
                 [
                     (LandIntakeRoles.GroupedUnder, "groupedUnder"), (LandIntakeRoles.MeasuredIn, "measuredIn"),
                     (LandIntakeRoles.SourceStatus, "sourceStatus"), (LandIntakeRoles.RestsOn, "restsOn"),
                     (LandIntakeRoles.InState, "inState"),
                 ])
            model.Thing(Named(predicate), predicate).Bind(role, predicate);

        void Worded(string name, string english, string german) => model.Thing(Named(name), name, ("wording", Words(english, german)));
        Worded("Water", "Water", "Wasser");
        Worded("Buildings", "Buildings", "Gebäude");
        model.Stating(Named("Water"), "order", 2).Stating(Named("Buildings"), "order", 1);
        Worded("Levels", "levels", "Geschosse");
        Worded("NoUnit", "a number", "eine Zahl");
        Worded("YesNo", "yes or no", "ja oder nein");
        Worded("Sourced", "Sourced", "Belegt");
        Worded("NoSource", "No source yet", "Noch keine Quelle");
        Worded("Held", "Held", "Vorhanden");
        Worded("ToRequest", "To request", "Anzufragen");
        model.Bind(LandIntakeRoles.NumberWithoutUnit, "NoUnit").Bind(LandIntakeRoles.YesOrNo, "YesNo")
            .Bind(LandIntakeRoles.Unsourced, "NoSource").Bind(LandIntakeRoles.LicenceHeld, "Held");

        model.Thing(Named("Building survey"), "Building survey", ("title", "Building heights"), ("address", "https://survey.example/heights"));
        Assumed(model, Population, "Buildings", "NoUnit", "Sourced", "population", "Einwohner");
        Assumed(model, Levels, "Buildings", "Levels", "Sourced", "townhome levels", "Geschosse der Reihenhäuser");
        Assumed(model, Irrigated, "Water", "YesNo", "NoSource", "food land irrigated", "Ackerland bewässert");
        model.Stating(Levels, "explanation", Words("Counted from the ground.", "Vom Boden gezählt."))
            .Stating(Levels, "workingNote", "The survey counts three.")
            .Relate(Levels, "restsOn", Named("Building survey"));

        model.Thing(Named("RunoffClass"), "RunoffClass");
        Worded("ShallowRunoff", "Shallow runoff", "Flacher Abfluss");
        Worded("FlowPath", "Flow path", "Fließweg");
        Worded("StandingWater", "Standing water", "Stehendes Wasser");
        model.Stating(Named("ShallowRunoff"), "shareOfLargestFlowAtLeast", 0.05).Stating(Named("FlowPath"), "shareOfLargestFlowAtLeast", 0.1)
            .Stating(Named("StandingWater"), "hollowAtLeastMetres", 0.5);
        foreach (var runoff in (string[])["ShallowRunoff", "FlowPath", "StandingWater"]) model.Relate(Named(runoff), "is", Named("RunoffClass"));
        model.Thing(LeastFlow, "RunoffClass shareOfLargestFlowAtLeast", ("namedProperty", "shareOfLargestFlowAtLeast"))
            .Relate(LeastFlow, "namesPropertyOf", Named("RunoffClass"));
        model.Thing(LeastHollow, "RunoffClass hollowAtLeastMetres", ("namedProperty", "hollowAtLeastMetres"))
            .Relate(LeastHollow, "namesPropertyOf", Named("RunoffClass"));
        Assumed(model, LeastFlow, "Water", "NoUnit", "NoSource", "least share of the flow", "geringster Anteil des Abflusses");
        Assumed(model, LeastHollow, "Water", "Levels", "NoSource", "least depth of a hollow", "geringste Tiefe einer Mulde");

        Worded("Street terms", "Street terms", "Straßenbedingungen");
        Worded("Soil terms", "Soil terms", "Bodenbedingungen");
        return model.Stating(Named("Soil terms"), "termsAddress", "https://soil.example/terms")
            .Relate(Named("Street terms"), "inState", Named("Held"))
            .Relate(Named("Soil terms"), "inState", Named("ToRequest"));
    }

    private static void Assumed(
        StudyChangeModel model, Guid assumption, string group, string unit, string status, string english, string german) =>
        model.Stating(assumption, "wording", Words(english, german))
            .Relate(assumption, "groupedUnder", Named(group))
            .Relate(assumption, "measuredIn", Named(unit))
            .Relate(assumption, "sourceStatus", Named(status));

    private static StudySources Read(string language = "en", StudyChangeModel? model = null)
    {
        var snapshot = (model ?? Register()).Build();
        return StudySourcesReader.Read(snapshot, StudyChangeReader.ReadStudy(snapshot, WillowBend.SubmissionId)!, language);
    }

    private static ListedAssumption Listed(StudySources sources, string name) =>
        sources.Groups.SelectMany(group => group.Assumptions).Single(assumption => assumption.Name == name);

    private static double? Number(AssumedValue value) => value.Value?.GetDouble();

    [Fact]
    public void Every_assumption_is_listed_under_its_group_in_the_order_the_groups_state()
    {
        var sources = Read();

        sources.Groups.Select(group => group.Title).Should().Equal("Buildings", "Water");
        sources.Groups[0].Assumptions.Select(assumption => assumption.Name).Should().Equal("population", "townhome levels");
        sources.Groups[1].Assumptions.Select(assumption => assumption.Name)
            .Should().Equal("food land irrigated", "least depth of a hollow", "least share of the flow");
    }

    [Fact]
    public void An_assumption_carries_its_unit_its_status_its_note_and_the_publications_it_rests_on()
    {
        var levels = Listed(Read(), "townhome levels");

        levels.Unit.Should().Be("levels");
        (levels.Status, levels.IsUnsourced).Should().Be(("Sourced", false));
        levels.Explanation.Should().Be("Counted from the ground.");
        levels.WorkingNote.Should().Be("The survey counts three.");
        levels.RestsOn.Should().Equal(new ListedReference("Building heights", "https://survey.example/heights"));
    }

    [Fact]
    public void An_assumption_with_no_source_yet_says_so()
    {
        var irrigated = Listed(Read(), "food land irrigated");

        (irrigated.Status, irrigated.IsUnsourced).Should().Be(("No source yet", true));
        irrigated.RestsOn.Should().BeEmpty();
    }

    [Fact]
    public void A_number_without_a_unit_and_a_yes_or_no_name_no_unit()
    {
        Listed(Read(), "population").Unit.Should().BeNull();
        Listed(Read(), "food land irrigated").Unit.Should().BeNull();
    }

    [Fact]
    public void The_value_is_the_one_this_study_states_and_the_models_own_where_it_states_none()
    {
        Number(Listed(Read(), "population").Values.Should().ContainSingle().Subject).Should().Be(500);
        Number(Listed(Read(), "townhome levels").Values.Should().ContainSingle().Subject).Should().Be(2);
        Number(Listed(Read(model: Register().Stating(Study, "townhomeLevels", 4)), "townhome levels").Values.Single()).Should().Be(4);
        Listed(Read(), "food land irrigated").Values.Single().Value!.Value.GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void A_value_the_model_works_out_for_this_study_is_shown()
    {
        var perPerson = Named("SiteStudy electricityPerPerson");
        var model = Register()
            .Thing(perPerson, "SiteStudy electricityPerPerson", ("namedProperty", "electricityPerPerson"))
            .Relate(perPerson, "namesPropertyOf", Named("SiteStudy"))
            .WorkingOut(Study, "SiteStudy", "electricityPerPerson", 15_122.4);
        Assumed(model, perPerson, "Buildings", "NoUnit", "Sourced", "electricity for each person", "Strom je Person");

        Number(Listed(Read(model: model), "electricity for each person").Values.Should().ContainSingle().Subject).Should().Be(15_122.4);
    }

    [Fact]
    public void A_value_nobody_states_is_unknown_and_the_assumption_is_listed_all_the_same() =>
        Listed(Read(model: Register().Stating(Site, "population", null)), "population").Values
            .Should().ContainSingle().Which.Value.Should().BeNull();

    [Fact]
    public void An_assumption_several_Things_state_shows_each_value_beside_the_Thing_it_is_of()
    {
        var values = Listed(Read(), "least share of the flow").Values;

        values.Select(value => (value.Of, Number(value))).Should().BeEquivalentTo([("Shallow runoff", (double?)0.05), ("Flow path", 0.1)]);
    }

    [Fact]
    public void An_assumption_one_Thing_states_does_not_name_it() =>
        Listed(Read(), "least depth of a hollow").Values.Should().ContainSingle().Which.Of.Should().BeNull();

    [Fact]
    public void Every_word_is_in_the_page_language_and_a_title_stays_as_it_was_published()
    {
        var sources = Read("de");

        sources.Groups.Select(group => group.Title).Should().Equal("Gebäude", "Wasser");
        var levels = Listed(sources, "Geschosse der Reihenhäuser");
        (levels.Unit, levels.Status, levels.Explanation).Should().Be(("Geschosse", "Belegt", "Vom Boden gezählt."));
        levels.RestsOn.Single().Title.Should().Be("Building heights");
        Listed(sources, "geringster Anteil des Abflusses").Values.Select(value => value.Of).Should().BeEquivalentTo("Flacher Abfluss", "Fließweg");
        sources.DataRequests.Single().Should().Be(new ListedDataRequest("Bodenbedingungen", "Anzufragen", "https://soil.example/terms"));
    }

    [Fact]
    public void A_language_the_model_has_no_words_in_is_answered_in_English() =>
        Read("sv").Groups.Select(group => group.Title).Should().Equal("Buildings", "Water");

    [Fact]
    public void The_data_requests_are_the_licences_not_yet_held() =>
        Read().DataRequests.Should().Equal(new ListedDataRequest("Soil terms", "To request", "https://soil.example/terms"));

    [Fact]
    public void A_model_that_binds_no_group_predicate_is_not_seeded_for_this_window()
    {
        var reading = () => Read(model: Register().Unbound(LandIntakeRoles.GroupedUnder));

        reading.Should().Throw<ModelNotSeededError>().WithMessage("*groupedUnder*");
    }

    [Fact]
    public async Task The_submitter_reads_the_sources_of_their_own_study()
    {
        await using var factory = Answering(Register());
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Headers.GetValues(SubmissionTicket.HeaderName).Should().ContainSingle();
        var answered = await response.Content.ReadFromJsonAsync<JsonElement>();
        answered.GetProperty("groups")[0].GetProperty("title").GetString().Should().Be("Gebäude");
        answered.GetProperty("dataRequests").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Another_submitters_reference_and_one_the_model_does_not_hold_are_answered_the_same()
    {
        await using var factory = Answering(Register());
        using var client = factory.CreateClient();

        var others = await AskAsync(factory, client, BrokerSnapshot.OtherSubmissionId, ThisAddress);
        var unknown = await AskAsync(factory, client, "0c1d2e3f-0000-4000-8000-000000000000", ThisAddress);

        others.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await unknown.Content.ReadAsStringAsync()).Should().Be(await others.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task No_ticket_and_a_ticket_for_another_address_are_refused()
    {
        await using var factory = Answering(Register());
        using var client = factory.CreateClient();

        var without = await client.PostAsJsonAsync("/submissions/sources",
            new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress, language = "de" });
        var others = await AskAsync(factory, client, WillowBend.SubmissionId, "someone@example.test");

        without.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        others.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await RefusalReading.ReadAsync(others)).Code.Should().Be(RefusalCode.AddressNotVerified);
    }

    [Fact]
    public async Task A_model_not_seeded_for_this_window_is_said_to_be_unavailable()
    {
        await using var factory = Answering(Register().Unbound(LandIntakeRoles.GroupedUnder));
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.ServiceUnavailable);
    }

    private static IntakeWebApplicationFactory Answering(StudyChangeModel model) =>
        new() { HandlerCallback = _ => ModelStub.Json(model.Answer()) };

    private static async Task<HttpResponseMessage> AskAsync(
        IntakeWebApplicationFactory factory, HttpClient client, string submissionId, string ticketFor)
    {
        (await client.PostAsJsonAsync("/submissions/verification", new { emailAddress = ticketFor })).EnsureSuccessStatusCode();
        var exchanged = await client.PostAsJsonAsync("/submissions/ticket",
            new { emailAddress = ticketFor, code = factory.Mailer.CodeSentTo(ticketFor) });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/sources")
        {
            Content = JsonContent.Create(new { submissionId, emailAddress = ThisAddress, language = "de" }),
        };
        request.Headers.Add(SubmissionTicket.HeaderName,
            (await exchanged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString());
        return await client.SendAsync(request);
    }
}
