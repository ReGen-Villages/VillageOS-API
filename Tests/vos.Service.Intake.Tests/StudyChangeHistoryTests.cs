using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using Xunit;
using static vos.Service.Intake.Tests.StudyChangeModel;
using RefusalCode = vos.Service.Intake.Models.RefusalCode;

namespace vos.Service.Intake.Tests;

public class StudyChangeHistoryTests
{
    private static readonly DateTime First = new(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Second = First.AddMinutes(5);
    private static readonly string ThisAddress = BrokerSnapshot.AddressOn("Willow Bend");

    private static ModelChange Value(DateTime at, Guid thing, string property, object? before, object? after) =>
        new(at, thing, "Thing", property, Element(before), Element(after), null);

    private static ModelChange Layout(DateTime at, Guid target, string name, bool withdrawn) =>
        new(at, Study, "Thing", null, null, null, new RelationshipChanged(HasStreetLayout, target, name, withdrawn));

    private static JsonElement? Element(object? value) => value is null ? null : JsonSerializer.SerializeToElement(value);

    private static StudyChangeHistory Read(bool more, params ModelChange[] changes)
    {
        var snapshot = new StudyChangeModel().Build();
        return StudyChangeHistoryReader.Read(
            StudyChangeReader.ReadInputs(snapshot), StudyChangeReader.ReadStudy(snapshot, WillowBend.SubmissionId)!, new ModelChanges(more, changes));
    }

    [Fact]
    public void What_was_changed_at_one_instant_is_one_step()
    {
        var history = Read(more: false,
            Value(First, Site, "population", 500, 800), Value(First, Study, "townhomeLevels", null, 3), Value(Second, Site, "population", 800, 900));

        history.Steps.Select(step => step.At).Should().Equal(First, Second);
        history.Steps[0].Changes.Select(change => change.InputId).Should().Equal(Population, Levels);
        history.Steps[0].Changes[1].Before.Should().BeNull();
        ((JsonElement)history.Steps[1].Changes[0].After!).GetInt32().Should().Be(900);
    }

    [Fact]
    public void Each_change_carries_the_words_of_its_input_in_every_language_the_model_states()
    {
        var snapshot = new StudyChangeModel()
            .Stating(Population, "wording", """{"en":"population","de":"Einwohner"}""")
            .Stating(HasStreetLayout, "wording", """{"en":"street layout","de":"Straßenführung"}""")
            .Build();

        var history = StudyChangeHistoryReader.Read(
            StudyChangeReader.ReadInputs(snapshot), StudyChangeReader.ReadStudy(snapshot, WillowBend.SubmissionId)!,
            new ModelChanges(More: false, [Value(First, Site, "population", 500, 800), Layout(First, Radial, "RadialLayout", withdrawn: false)]));

        history.Steps.Should().ContainSingle().Which.Changes.Select(change => change.InputWording?["de"])
            .Should().Equal("Einwohner", "Straßenführung");
    }

    [Fact]
    public void A_choice_replaced_is_one_change_from_the_Thing_withdrawn_to_the_Thing_made()
    {
        var history = Read(more: false,
            Layout(First, Grid, "GridLayout", withdrawn: true), Layout(First, Radial, "RadialLayout", withdrawn: false));

        history.Steps.Should().ContainSingle().Which.Changes.Should().ContainSingle()
            .Which.Should().Be(new StudyInputChange(
                Study, "Thing", HasStreetLayout, new ChosenThing(Grid, "GridLayout"), new ChosenThing(Radial, "RadialLayout")));
    }

    [Fact]
    public void A_value_withdrawn_is_a_change_to_nothing() =>
        Read(more: false, Value(First, Study, "townhomeLevels", 3, null)).Steps.Should().ContainSingle()
            .Which.Changes.Should().ContainSingle().Which.After.Should().BeNull();

    // The property is marked on another kind, so the model was asked for it on every Thing of the study.
    [Fact]
    public void A_property_not_marked_on_the_Things_own_kind_is_left_out() =>
        Read(more: false, Value(First, UrbanLand, "population", 1, 2)).Steps.Should().BeEmpty();

    [Fact]
    public void A_choice_the_model_offers_only_on_another_kind_is_left_out() =>
        Read(more: false, Layout(First, Grid, "GridLayout", withdrawn: false) with { ThingId = Site }).Steps.Should().BeEmpty();

    [Fact]
    public async Task An_engine_that_cannot_answer_what_changed_is_said_to_be_unavailable()
    {
        await using var factory = new IntakeWebApplicationFactory
        {
            HandlerCallback = request => request.RequestUri!.AbsolutePath == "/api/temporal/changes"
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : ModelStub.Json(new StudyChangeModel().Answer()),
        };
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await RefusalReading.ReadAsync(response)).Code.Should().Be(RefusalCode.ServiceUnavailable);
    }

    [Fact]
    public void The_oldest_step_is_left_out_when_older_changes_were_cut_because_it_may_not_be_whole()
    {
        var history = Read(more: true, Value(First, Site, "population", 500, 800), Value(Second, Site, "population", 800, 900));

        history.More.Should().BeTrue();
        history.Steps.Should().ContainSingle().Which.At.Should().Be(Second);
    }

    [Fact]
    public async Task The_model_is_asked_once_for_the_marked_inputs_of_the_studys_own_Things()
    {
        var asked = new List<JsonElement>();
        await using var factory = Answering(new StudyChangeModel(), asked);
        using var client = factory.CreateClient();

        var response = await AskAsync(factory, client, WillowBend.SubmissionId, ThisAddress);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Headers.GetValues(SubmissionTicket.HeaderName).Should().ContainSingle();
        var step = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("steps").EnumerateArray().Should().ContainSingle().Subject;
        step.GetProperty("changes")[0].GetProperty("before").GetInt32().Should().Be(500);
        var question = asked.Should().ContainSingle().Subject;
        Guids(question, "things").Should().BeEquivalentTo([StudyChangeModel.Submission, Site, Study, UrbanLand, FoodLand, Greenhouse]);
        question.GetProperty("properties").EnumerateArray().Select(name => name.GetString())
            .Should().Contain(["population", "statedSharePercent", "townhomeLevels"]).And.NotContain("notes");
        Guids(question, "predicates").Should().BeEquivalentTo([HasStreetLayout, LastChangedBy]);
        question.TryGetProperty("since", out _).Should().BeFalse("each Thing's changes start after it was made");
    }

    [Fact]
    public async Task Another_submitters_reference_and_one_the_model_does_not_hold_are_answered_the_same_and_ask_for_no_changes()
    {
        var asked = new List<JsonElement>();
        await using var factory = Answering(new StudyChangeModel(), asked);
        using var client = factory.CreateClient();

        var others = await AskAsync(factory, client, BrokerSnapshot.OtherSubmissionId, ThisAddress);
        var unknown = await AskAsync(factory, client, "0c1d2e3f-0000-4000-8000-000000000000", ThisAddress);

        others.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await unknown.Content.ReadAsStringAsync()).Should().Be(await others.Content.ReadAsStringAsync());
        asked.Should().BeEmpty();
    }

    [Fact]
    public async Task No_ticket_and_a_ticket_for_another_address_are_refused()
    {
        await using var factory = Answering(new StudyChangeModel(), []);
        using var client = factory.CreateClient();

        var without = await client.PostAsJsonAsync("/submissions/changes/history", new { submissionId = WillowBend.SubmissionId, emailAddress = ThisAddress });
        var others = await AskAsync(factory, client, WillowBend.SubmissionId, "someone@example.test");

        without.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        others.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await RefusalReading.ReadAsync(others)).Code.Should().Be(RefusalCode.AddressNotVerified);
    }

    private static List<Guid> Guids(JsonElement question, string field) =>
        [.. question.GetProperty(field).EnumerateArray().Select(id => id.GetGuid())];

    private static IntakeWebApplicationFactory Answering(StudyChangeModel model, List<JsonElement> asked) => new()
    {
        HandlerCallback = request =>
        {
            if (request.RequestUri!.AbsolutePath != "/api/temporal/changes") return ModelStub.Json(model.Answer());
            asked.Add(JsonSerializer.Deserialize<JsonElement>(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()));
            return ModelStub.Json($$"""
                { "More": false, "Changes": [ { "At": "2026-12-22T09:00:00Z", "ThingId": "{{Site}}", "ThingName": "Willow Bend Site",
                  "Property": "population", "Before": 500, "After": 800, "Relationship": null } ] }
                """);
        },
    };

    private static async Task<HttpResponseMessage> AskAsync(
        IntakeWebApplicationFactory factory, HttpClient client, string submissionId, string ticketFor)
    {
        (await client.PostAsJsonAsync("/submissions/verification", new { emailAddress = ticketFor })).EnsureSuccessStatusCode();
        var exchanged = await client.PostAsJsonAsync("/submissions/ticket",
            new { emailAddress = ticketFor, code = factory.Mailer.CodeSentTo(ticketFor) });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/submissions/changes/history")
        {
            Content = JsonContent.Create(new { submissionId, emailAddress = ThisAddress }),
        };
        request.Headers.Add(SubmissionTicket.HeaderName,
            (await exchanged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticket").GetString());
        return await client.SendAsync(request);
    }
}
