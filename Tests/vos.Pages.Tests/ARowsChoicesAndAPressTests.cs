using System.Text.Json;
using Xunit;

namespace vos.Pages.Tests;

public class ARowsChoicesAndAPressTests
{
    private const string English = "en";
    private const string CatchmentsPage = "ad9d2665-b93d-5447-9d9e-39ea6cb1e085";
    private const string Springs = "Springs waiting for a decision";
    private const string ColdSpring = "d5abcde5-800f-578f-8cb8-89b66825f468";
    private const string DecidedAs = "ae41e56e-ac72-5396-9c35-657dcb561b1c";
    private const string Capped = "2420729f-9c3e-5e20-a37c-41bfaaea0e39";
    private const string Left = "2ab3fd24-8196-5c5e-8007-7883d6bc293f";
    private const string FlowTest = "listed:1";
    private const string RecordAsReviewed = "listed:2";
    private const string TapForTheReservoir = "listed:0";
    private const string Tapped = "bd8e352e-5658-547f-97b0-390dc939bf7f";
    private const string OldSpring = "f2a57e59-064c-5215-a563-f00dc8b91d19";
    private const string ReportASpring = "Report a spring";
    private const int MostRows = 50;
    private static readonly CancellationToken s_none = CancellationToken.None;

    [Fact]
    public async Task A_row_is_offered_the_models_choices_in_its_language_and_each_listed_choice_by_its_place()
    {
        using var reader = new PageReader();

        var offered = await OfferedOnColdSpringAsync(reader, "de");

        var choices = offered.GetProperty("choices").EnumerateArray()
            .ToDictionary(choice => choice.GetProperty("key").GetString()!, choice => choice.GetProperty("label").GetString()!);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["listed:0"] = "Tap for the reservoir",
                [Capped] = "Verschließen",
                [Left] = "Belassen",
                [FlowTest] = "Ask for a flow test",
                [RecordAsReviewed] = "Record as reviewed",
            },
            choices);
        var row = Assert.Single(offered.GetProperty("rows").EnumerateArray());
        Assert.Equal(ColdSpring, row.GetProperty("id").GetString());
        Assert.Equal("Cold spring", row.GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_listed_choice_in_the_place_of_a_Thing_the_model_offers_stands_for_that_Thing_and_relates_the_row_to_it()
    {
        using var reader = new PageReader();

        var tap = ChoiceKeyed(await OfferedOnColdSpringAsync(reader, English), TapForTheReservoir);
        var composed = await ComposedOnColdSpringAsync(reader, TapForTheReservoir, "{}");

        Assert.Equal(Tapped, tap.GetProperty("standsFor").GetProperty("id").GetString());
        Assert.Equal(
            JsonSerializer.Serialize(new object[]
            {
                new { write = "relate", predicate = "decidedAs", subjectId = ColdSpring, predicateId = DecidedAs, targetId = Tapped },
                new { write = "stamp", thingId = ColdSpring, property = "decidedAt" },
            }),
            composed.GetProperty("writes").GetRawText());
    }

    [Fact]
    public async Task A_page_lists_each_action_list_with_its_waiting_rows_and_each_choice_with_where_it_writes()
    {
        using var reader = new PageReader();

        var listed = await ListedOnTheCatchmentsPageAsync(reader);

        var springs = Assert.Single(listed.GetProperty("actionLists").EnumerateArray());
        Assert.Equal(Springs, springs.GetProperty("widget").GetString());
        Assert.Equal(["Cold spring", "Fern spring", "Rock spring"], springs.GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("name").GetString()));
        Assert.Equal(0, springs.GetProperty("rowsNotShown").GetInt32());
        Assert.Equal(
            JsonSerializer.Serialize(new object[]
            {
                new { write = "relate", predicate = "decidedAs", to = new { id = Capped, name = "capped" } },
                new { write = "stamp", property = "decidedAt" },
            }),
            ChoiceKeyed(springs, Capped).GetProperty("writes").GetRawText());
        Assert.Equal(
            JsonSerializer.Serialize(new object[] { new { write = "post", via = "echo" }, new { write = "stamp", property = "decidedAt" } }),
            ChoiceKeyed(springs, FlowTest).GetProperty("writes").GetRawText());
    }

    [Fact]
    public async Task What_each_choice_is_listed_as_writing_is_what_a_press_on_it_composes()
    {
        using var reader = new PageReader();
        var springs = (await ListedOnTheCatchmentsPageAsync(reader)).GetProperty("actionLists")[0];

        foreach (var choice in springs.GetProperty("choices").EnumerateArray())
        {
            var key = choice.GetProperty("key").GetString()!;
            var answers = key == FlowTest ? """{"days": "3", "reservoir": "North pond"}""" : "{}";
            var composed = (await ComposedOnColdSpringAsync(reader, key, answers)).GetProperty("writes").EnumerateArray().Select(write => write.GetProperty("write").GetString() switch
            {
                "post" => $"post {write.GetProperty("via").GetString()}",
                "relate" => $"relate {write.GetProperty("predicate").GetString()} {write.GetProperty("targetId").GetString()}",
                _ => $"stamp {write.GetProperty("property").GetString()}",
            });
            var listed = choice.GetProperty("writes").EnumerateArray().Select(write => write.GetProperty("write").GetString() switch
            {
                "post" => $"post {write.GetProperty("via").GetString()}",
                "relate" => $"relate {write.GetProperty("predicate").GetString()} {write.GetProperty("to").GetProperty("id").GetString()}",
                _ => $"stamp {write.GetProperty("property").GetString()}",
            });

            Assert.Equal(composed, listed);
        }
        Assert.Equal(5, springs.GetProperty("choices").GetArrayLength());
    }

    [Fact]
    public async Task With_no_row_named_a_choice_that_asks_for_itself_says_its_Things_are_read_for_a_row_and_gives_none()
    {
        using var reader = new PageReader();

        var springs = (await ListedOnTheCatchmentsPageAsync(reader)).GetProperty("actionLists")[0];

        var reservoir = ChoiceKeyed(springs, FlowTest).GetProperty("asks")[1];
        Assert.False(reservoir.TryGetProperty("from", out _));
        Assert.True(reservoir.GetProperty("fromReadForARow").GetBoolean());
    }

    [Fact]
    public async Task A_page_lists_each_form_with_its_fields_the_Things_a_field_is_chosen_from_and_where_it_posts()
    {
        using var reader = new PageReader();

        var form = Assert.Single((await ListedOnTheCatchmentsPageAsync(reader)).GetProperty("forms").EnumerateArray());

        Assert.Equal(ReportASpring, form.GetProperty("widget").GetString());
        Assert.Equal("Send the report", form.GetProperty("label").GetString());
        var fields = form.GetProperty("asks").EnumerateArray().ToList();
        Assert.Equal(["name", "flowM3PerDay", "catchment", "seenAt"], fields.Select(field => field.GetProperty("key").GetString()));
        Assert.Equal(["text", "number", "choice", "datetime"], fields.Select(field => field.GetProperty("kind").GetString()));
        Assert.True(fields[3].GetProperty("optional").GetBoolean());
        Assert.Contains("Upper terrace", fields[2].GetProperty("from").EnumerateArray().Select(catchment => catchment.GetProperty("name").GetString()));
        Assert.Equal(JsonSerializer.Serialize(new object[] { new { write = "post", via = "echo" } }), form.GetProperty("writes").GetRawText());
        Assert.True(form.GetProperty("pressable").GetBoolean());
    }

    [Fact]
    public async Task A_page_shows_as_many_rows_of_an_action_list_as_asked_and_says_how_many_more_wait()
    {
        using var reader = new PageReader();

        var springs = JsonDocument.Parse(await reader.ListActionsAsync(CatchmentsPage, null, null, null, 2, English, RecordedModel.OfTheCatchmentsSeed(), s_none))
            .RootElement.GetProperty("actionLists")[0];

        Assert.Equal(["Cold spring", "Fern spring"], springs.GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("name").GetString()));
        Assert.Equal(1, springs.GetProperty("rowsNotShown").GetInt32());
    }

    [Fact]
    public async Task A_page_with_no_action_list_and_no_form_says_so_in_words()
    {
        using var reader = new PageReader();

        var listed = JsonDocument.Parse(await reader.ListActionsAsync(
            HandBuiltModel.ReservoirCapacitiesPageId, null, null, null, MostRows, English, new ReadsAnsweredFromMemory(), s_none)).RootElement;

        Assert.Empty(listed.GetProperty("actionLists").EnumerateArray());
        Assert.Empty(listed.GetProperty("forms").EnumerateArray());
        Assert.Equal("This page holds no action list and no form, so there is nothing on it to press.", listed.GetProperty("nothingToPress").GetString());
    }

    [Fact]
    public async Task A_page_asked_for_one_form_by_its_title_lists_that_form_alone()
    {
        using var reader = new PageReader();

        var listed = JsonDocument.Parse(await reader.ListActionsAsync(
            CatchmentsPage, ReportASpring, null, null, MostRows, English, RecordedModel.OfTheCatchmentsSeed(), s_none)).RootElement;

        Assert.Empty(listed.GetProperty("actionLists").EnumerateArray());
        Assert.Equal(ReportASpring, Assert.Single(listed.GetProperty("forms").EnumerateArray()).GetProperty("widget").GetString());
    }

    [Fact]
    public async Task An_action_list_that_cannot_be_read_is_listed_as_unreadable_beside_the_form_that_can()
    {
        using var reader = new PageReader();
        var stateReadsFail = new ReadsAnsweredFromMemory { EachReadWaitsFor = Task.FromException(new HttpRequestException("The states cannot be read")) };

        var listed = JsonDocument.Parse(await reader.ListActionsAsync(
            HandBuiltModel.ReservoirsToDrainPageId, null, null, null, MostRows, English, stateReadsFail, s_none)).RootElement;

        var unreadable = Assert.Single(listed.GetProperty("actionLists").EnumerateArray());
        Assert.Equal(HandBuiltModel.DrainWidget, unreadable.GetProperty("widget").GetString());
        Assert.Contains("The states cannot be read", unreadable.GetProperty("unreadable").GetString());
        var form = Assert.Single(listed.GetProperty("forms").EnumerateArray());
        Assert.Equal(HandBuiltModel.GateCodeForm, form.GetProperty("widget").GetString());
        Assert.True(form.TryGetProperty("asks", out _));
    }

    [Fact]
    public async Task A_press_on_a_widget_that_is_neither_an_action_list_nor_a_form_is_refused_with_its_title()
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.ComposePressAsync(
            CatchmentsPage, "Every catchment", null, ColdSpring, Capped, "{}", English, RecordedModel.OfTheCatchmentsSeed(), s_none));

        Assert.Equal("Only an action list or a form is pressed, and this widget is neither: \"Every catchment\"", refused.Message);
    }

    [Fact]
    public async Task A_row_named_without_its_widget_is_refused()
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() =>
            reader.ListActionsAsync(CatchmentsPage, null, null, ColdSpring, MostRows, English, RecordedModel.OfTheCatchmentsSeed(), s_none));

        Assert.Equal("A row is named with the action widget that lists it.", refused.Message);
    }

    [Theory]
    [InlineData("Old spring")]
    [InlineData(OldSpring)]
    public async Task A_row_already_decided_is_refused_saying_what_was_decided(string row)
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.ComposePressAsync(
            CatchmentsPage, Springs, null, row, Capped, "{}", English, RecordedModel.OfTheCatchmentsSeed(), s_none));

        Assert.Equal($"The row \"Old spring\" was already decided: \"capped\". It was asked as: {JsonSerializer.Serialize(row)}", refused.Message);
    }

    [Fact]
    public async Task A_forms_press_posts_the_body_of_the_shared_case_to_the_route_the_form_names()
    {
        using var reader = new PageReader();
        var shared = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shared", "aFormsPress.case.json"))).RootElement;

        var composed = await ComposedOnTheFormAsync(reader, shared.GetProperty("answers").GetRawText());

        Assert.Equal(
            JsonSerializer.Serialize(new object[] { new { write = "post", via = "echo", body = shared.GetProperty("posted") } }),
            composed.GetProperty("writes").GetRawText());
        Assert.Equal(ReportASpring, composed.GetProperty("widget").GetString());
        Assert.False(composed.TryGetProperty("row", out _));
    }

    [Theory]
    [InlineData("""{"flowM3PerDay": "4", "catchment": "Upper terrace"}""", "\"name\"")]
    [InlineData("""{"name": "Moss spring", "flowM3PerDay": "4", "catchment": "Upper terrace", "depth": "2"}""", "\"depth\"")]
    [InlineData("""{"name": "Moss spring", "flowM3PerDay": "4", "catchment": "A catchment the model does not hold"}""", "\"A catchment the model does not hold\"")]
    public async Task A_forms_press_is_refused_an_answer_missing_one_not_asked_for_or_one_its_field_does_not_offer(string answers, string named)
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => ComposedOnTheFormAsync(reader, answers));

        Assert.Contains(named, refused.Message);
    }

    [Fact]
    public async Task A_page_lists_the_check_a_form_offers_by_its_label()
    {
        using var reader = new PageReader();

        var form = Assert.Single((await ListedOnTheCatchmentsPageAsync(reader)).GetProperty("forms").EnumerateArray());

        Assert.Equal("Check the report", form.GetProperty("check").GetString());
    }

    [Fact]
    public async Task A_forms_check_posts_the_body_of_the_shared_case_to_the_route_the_form_names_and_answers_what_the_service_said()
    {
        using var reader = new PageReader();
        var shared = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shared", "aFormsPress.case.json"))).RootElement;
        var service = new AServiceAnsweringPosts("""{"said": "The flow is usual for this catchment"}""");

        var answer = await CheckedOnTheFormAsync(reader, shared.GetProperty("answers").GetRawText(), service);

        var (path, body) = Assert.Single(service.Posted);
        Assert.Equal("/api/endpoints/echo", path);
        Assert.Equal(JsonSerializer.Serialize(shared.GetProperty("postedToCheck")), body);
        Assert.Equal("Check the report", answer.GetProperty("check").GetString());
        Assert.Equal("The flow is usual for this catchment", answer.GetProperty("said").GetString());
        Assert.False(answer.TryGetProperty("refused", out _));
    }

    [Fact]
    public async Task A_check_the_service_refuses_answers_its_words()
    {
        using var reader = new PageReader();

        var answer = await CheckedOnTheFormAsync(
            reader, """{"name": "Moss spring", "flowM3PerDay": "4", "catchment": "Upper terrace"}""",
            new AServiceAnsweringPosts("""{"error": "A spring of that name is already reported"}"""));

        Assert.Equal("A spring of that name is already reported", answer.GetProperty("refused").GetString());
        Assert.False(answer.TryGetProperty("said", out _));
    }

    [Theory]
    [InlineData("""{"flowM3PerDay": "4", "catchment": "Upper terrace"}""", "\"name\"")]
    [InlineData("""{"name": "Moss spring", "flowM3PerDay": "4", "catchment": "A catchment the model does not hold"}""", "\"A catchment the model does not hold\"")]
    public async Task A_forms_check_is_refused_an_answer_missing_or_not_offered_and_nothing_is_posted(string answers, string named)
    {
        using var reader = new PageReader();
        var service = new AServiceAnsweringPosts("{}");

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => CheckedOnTheFormAsync(reader, answers, service));

        Assert.Contains(named, refused.Message);
        Assert.Empty(service.Posted);
    }

    [Fact]
    public async Task A_check_of_an_action_list_is_refused_because_only_a_form_offers_one()
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckFormAsync(
            CatchmentsPage, Springs, null, "{}", English, new AServiceAnsweringPosts("{}"), s_none));

        Assert.Contains("offers no check", refused.Message);
    }

    [Fact]
    public async Task A_check_of_a_form_that_asks_a_secret_is_refused_without_showing_or_posting_it()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.CheckFormAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.GateCodeForm, null, """{"gateCode": "4711-secret"}""", English, model, s_none));

        Assert.Contains("secret", refused.Message);
        Assert.DoesNotContain("4711-secret", refused.Message);
        Assert.Empty(model.Posted);
    }

    private static async Task<JsonElement> CheckedOnTheFormAsync(PageReader reader, string answersJson, IPageReads reads) =>
        JsonDocument.Parse(await reader.CheckFormAsync(CatchmentsPage, ReportASpring, null, answersJson, English, reads, s_none)).RootElement;

    private sealed class AServiceAnsweringPosts(string answer) : IPageReads
    {
        private readonly RecordedModel _model = RecordedModel.OfTheCatchmentsSeed();

        public List<(string Path, string Body)> Posted { get; } = [];

        public Task<SelectedThings> SelectAsync(string selectorJson, CancellationToken cancellation) => _model.SelectAsync(selectorJson, cancellation);

        public Task<string> GetAsync(string path, CancellationToken cancellation) => _model.GetAsync(path, cancellation);

        public Task<string> PostAsync(string path, string bodyJson, CancellationToken cancellation)
        {
            Posted.Add((path, bodyJson));
            return Task.FromResult(answer);
        }
    }

    [Fact]
    public async Task A_form_that_asks_a_secret_is_listed_as_not_pressable_and_a_press_on_it_never_reads_the_answers()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory();

        var listed = JsonDocument.Parse(await reader.ListActionsAsync(
            HandBuiltModel.ReservoirsToDrainPageId, null, null, null, MostRows, English, model, s_none)).RootElement;
        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.ComposePressAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.GateCodeForm, null, null, null, """{"gateCode": "4711-secret"}""", English, model, s_none));

        var form = Assert.Single(listed.GetProperty("forms").EnumerateArray());
        Assert.False(form.GetProperty("pressable").GetBoolean());
        Assert.Contains("secret", form.GetProperty("notPressable").GetString());
        Assert.DoesNotContain("4711-secret", refused.Message);
        Assert.Contains("secret", refused.Message);
    }

    [Theory]
    [InlineData(ColdSpring, null, "A press on a form names no row and no choice.")]
    [InlineData(null, "listed:0", "A press on a form names no row and no choice.")]
    public async Task A_forms_press_that_names_a_row_or_a_choice_is_refused(string? row, string? choice, string words)
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.ComposePressAsync(
            CatchmentsPage, ReportASpring, null, row, choice, "{}", English, RecordedModel.OfTheCatchmentsSeed(), s_none));

        Assert.Equal(words, refused.Message);
    }

    [Theory]
    [InlineData(null, Capped)]
    [InlineData(ColdSpring, null)]
    public async Task A_press_on_an_action_list_that_names_no_row_or_no_choice_is_refused(string? row, string? choice)
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.ComposePressAsync(
            CatchmentsPage, Springs, null, row, choice, "{}", English, RecordedModel.OfTheCatchmentsSeed(), s_none));

        Assert.Equal("A press on an action list names the row and the choice.", refused.Message);
    }

    [Fact]
    public async Task A_choice_the_model_offers_says_which_Thing_it_stands_for()
    {
        using var reader = new PageReader();

        var capped = ChoiceKeyed(await OfferedOnColdSpringAsync(reader, English), Capped);

        Assert.Equal(Capped, capped.GetProperty("standsFor").GetProperty("id").GetString());
        Assert.Equal("capped", capped.GetProperty("standsFor").GetProperty("name").GetString());
        Assert.Empty(capped.GetProperty("asks").EnumerateArray());
        Assert.True(capped.GetProperty("pressable").GetBoolean());
    }

    [Fact]
    public async Task A_choice_lists_what_it_asks_and_the_Things_a_field_is_chosen_from_for_that_row()
    {
        using var reader = new PageReader();

        var flowTest = ChoiceKeyed(await OfferedOnColdSpringAsync(reader, English), FlowTest);

        var asks = flowTest.GetProperty("asks").EnumerateArray().ToList();
        Assert.Equal(["days", "reservoir", "note"], asks.Select(field => field.GetProperty("key").GetString()));
        Assert.Equal("number", asks[0].GetProperty("kind").GetString());
        Assert.True(asks[2].GetProperty("optional").GetBoolean());
        var reservoirs = asks[1].GetProperty("from").EnumerateArray().ToList();
        Assert.Equal(
            ["Meadow pond", "North cistern", "North pond", "South pond", "Terrace cistern"],
            reservoirs.Select(reservoir => reservoir.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
        Assert.All(reservoirs, reservoir => Assert.True(reservoir.TryGetProperty("capacityM3", out _)));
    }

    [Fact]
    public async Task A_row_given_by_its_name_is_the_row_given_by_its_identifier()
    {
        using var reader = new PageReader();
        var model = RecordedModel.OfTheCatchmentsSeed();

        var byName = await reader.ListActionsAsync(CatchmentsPage, Springs, null, "Cold spring", MostRows, English, model, s_none);

        Assert.Equal(JsonDocument.Parse(await reader.ListActionsAsync(CatchmentsPage, Springs, null, ColdSpring, MostRows, English, model, s_none)).RootElement.ToString(),
            JsonDocument.Parse(byName).RootElement.ToString());
    }

    [Theory]
    [InlineData("Old spring")]
    [InlineData("f2a57e59-064c-5215-a563-f00dc8b91d19")]
    [InlineData("A spring nobody named")]
    public async Task A_row_the_widget_does_not_list_is_refused_with_what_was_asked(string row)
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() =>
            reader.ListActionsAsync(CatchmentsPage, Springs, null, row, MostRows, English, RecordedModel.OfTheCatchmentsSeed(), s_none));

        Assert.EndsWith(JsonSerializer.Serialize(row), refused.Message);
    }

    [Theory]
    [InlineData("A widget nobody titled")]
    [InlineData("Every catchment")]
    public async Task Only_an_action_widget_of_the_page_offers_choices(string widget)
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() =>
            reader.ListActionsAsync(CatchmentsPage, widget, null, ColdSpring, MostRows, English, RecordedModel.OfTheCatchmentsSeed(), s_none));

        Assert.EndsWith(JsonSerializer.Serialize(widget), refused.Message);
    }

    [Fact]
    public async Task A_press_on_a_choice_the_model_offers_relates_the_row_to_it_and_then_stamps_the_row()
    {
        using var reader = new PageReader();

        var composed = await ComposedOnColdSpringAsync(reader, Capped, "{}");

        Assert.Equal(
            JsonSerializer.Serialize(new object[]
            {
                new { write = "relate", predicate = "decidedAs", subjectId = ColdSpring, predicateId = DecidedAs, targetId = Capped },
                new { write = "stamp", thingId = ColdSpring, property = "decidedAt" },
            }),
            composed.GetProperty("writes").GetRawText());
    }

    [Fact]
    public async Task A_press_on_a_choice_with_its_own_route_posts_the_row_by_name_and_what_was_asked_then_stamps()
    {
        using var reader = new PageReader();

        var composed = await ComposedOnColdSpringAsync(reader, FlowTest, """{"days": "3", "reservoir": "North pond", "note": ""}""");

        Assert.Equal(
            JsonSerializer.Serialize(new object[]
            {
                new { write = "post", via = "echo", body = new { view = "flowTest", record = "Cold spring", days = 3, reservoir = "North pond" } },
                new { write = "stamp", thingId = ColdSpring, property = "decidedAt" },
            }),
            composed.GetProperty("writes").GetRawText());
    }

    [Fact]
    public async Task A_press_posted_to_a_platform_route_also_carries_the_rows_identifier()
    {
        using var reader = new PageReader();

        var composed = await ComposedOnColdSpringAsync(reader, RecordAsReviewed, "{}");

        Assert.Equal(
            JsonSerializer.Serialize(new { write = "post", via = "/api/operator-activity", body = new { view = "reviewed", record = "Cold spring", recordId = ColdSpring } }),
            composed.GetProperty("writes")[0].GetRawText());
    }

    [Theory]
    [InlineData("""{"reservoir": "North pond"}""", "\"days\"")]
    [InlineData("""{"days": "3", "reservoir": "North pond", "litres": "40"}""", "\"litres\"")]
    [InlineData("""{"days": "3", "reservoir": "A pond the model does not hold"}""", "\"A pond the model does not hold\"")]
    public async Task A_press_is_refused_an_answer_missing_one_not_asked_for_or_one_its_field_does_not_offer(string answers, string named)
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => ComposedOnColdSpringAsync(reader, FlowTest, answers));

        Assert.Contains(named, refused.Message);
    }

    [Fact]
    public async Task A_press_on_a_choice_the_row_is_not_offered_is_refused_with_the_key_asked()
    {
        using var reader = new PageReader();

        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => ComposedOnColdSpringAsync(reader, "listed:9", "{}"));

        Assert.EndsWith("\"listed:9\"", refused.Message);
    }

    [Fact]
    public async Task A_choice_that_asks_a_secret_is_offered_as_not_pressable_and_a_press_on_it_never_reads_the_answers()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory();

        var offered = await OfferedOnARowAsync(reader, HandBuiltModel.ReservoirLevelsPageId, HandBuiltModel.GateWidget, HandBuiltModel.AsenReservoirId, English, model);
        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.ComposePressAsync(
            HandBuiltModel.ReservoirLevelsPageId, HandBuiltModel.GateWidget, null, HandBuiltModel.AsenReservoirId, "listed:0",
            """{"gateCode": "4711-secret"}""", English, model, s_none));

        var choice = Assert.Single(offered.GetProperty("choices").EnumerateArray());
        Assert.False(choice.GetProperty("pressable").GetBoolean());
        Assert.Contains("secret", choice.GetProperty("notPressable").GetString());
        Assert.DoesNotContain("4711-secret", refused.Message);
        Assert.Contains("secret", refused.Message);
    }

    [Fact]
    public async Task A_form_that_adds_to_the_model_is_listed_as_not_pressable_and_a_press_on_it_is_refused()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedWhoseWidgetsChangeTheModel());

        var listed = JsonDocument.Parse(await reader.ListActionsAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.AddAReservoirForm, null, null, MostRows, English, model, s_none)).RootElement;
        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.ComposePressAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.AddAReservoirForm, null, null, null,
            """{"name": "Reservoir 9", "capacity": 40}""", English, model, s_none));

        var form = Assert.Single(listed.GetProperty("forms").EnumerateArray());
        AssertChangesTheModelAndIsNotPressable(form);
        Assert.Contains("changes the model", refused.Message);
    }

    [Fact]
    public async Task A_choice_that_changes_its_row_in_the_model_is_offered_as_not_pressable_and_a_press_on_it_is_refused()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedWhoseWidgetsChangeTheModel());

        var offered = await OfferedOnARowAsync(
            reader, HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.CorrectWidget, HandBuiltModel.AsenReservoirId, English, model);
        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => reader.ComposePressAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.CorrectWidget, null, HandBuiltModel.AsenReservoirId, "listed:0",
            """{"capacity": 40}""", English, model, s_none));

        var choice = Assert.Single(offered.GetProperty("choices").EnumerateArray());
        AssertChangesTheModelAndIsNotPressable(choice);
        Assert.Contains("changes the model", refused.Message);
    }

    [Fact]
    public async Task A_row_the_model_words_by_language_is_listed_and_asked_for_by_the_words_of_the_language_asked()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedWhoseReservoirsAreListedByTheirWords(
            (HandBuiltModel.AsenReservoirId, "Ridge reservoir", "Bergspeicher")));

        var offered = await OfferedOnARowAsync(
            reader, HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.DrainWidget, "Bergspeicher", "de", model);

        var row = Assert.Single(offered.GetProperty("rows").EnumerateArray());
        Assert.Equal(HandBuiltModel.AsenReservoirId, row.GetProperty("id").GetString());
        Assert.Equal("Bergspeicher", row.GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_press_names_a_row_by_the_words_it_was_listed_under_in_another_language()
    {
        var pressed = await PressedOnTheWordedRowAsync("Bergspeicher", (HandBuiltModel.AsenReservoirId, "Ridge reservoir", "Bergspeicher"));

        Assert.Equal(HandBuiltModel.AsenReservoirId, pressed.GetProperty("row").GetProperty("id").GetString());
        Assert.Equal("Ridge reservoir", pressed.GetProperty("row").GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("Ridge reservoir", "Hangspeicher")]
    [InlineData("Slope reservoir", "Ridge reservoir")]
    public async Task A_press_on_words_that_two_rows_carry_in_any_language_is_refused_with_both_identifiers(string english, string german)
    {
        var refused = await Assert.ThrowsAsync<PageNotReadException>(() => PressedOnTheWordedRowAsync(
            "Ridge reservoir",
            (HandBuiltModel.AsenReservoirId, "Ridge reservoir", "Bergspeicher"), (HandBuiltModel.OstraReservoirId, english, german)));

        Assert.Contains("More than one row", refused.Message);
        Assert.Contains(HandBuiltModel.AsenReservoirId, refused.Message);
        Assert.Contains(HandBuiltModel.OstraReservoirId, refused.Message);
    }

    private static async Task<JsonElement> PressedOnTheWordedRowAsync(string row, params (string Reservoir, string English, string German)[] worded)
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedWhoseReservoirsAreListedByTheirWords(worded));
        return JsonDocument.Parse(await reader.ComposePressAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.DrainWidget, null, row, HandBuiltModel.Drained, "{}", English, model, s_none)).RootElement;
    }

    private static void AssertChangesTheModelAndIsNotPressable(JsonElement listed)
    {
        Assert.False(listed.GetProperty("pressable").GetBoolean());
        Assert.Contains("changes the model", listed.GetProperty("notPressable").GetString());
        Assert.Equal("change", Assert.Single(listed.GetProperty("writes").EnumerateArray()).GetProperty("write").GetString());
    }

    [Fact]
    public async Task A_choice_that_reaches_a_state_is_offered_and_pressed_only_on_a_row_in_that_state()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedWithADecisionOfferedInOneState())
        {
            ReservoirsListedAsRunningLow = [HandBuiltModel.OstraReservoirId],
        };
        async Task<IEnumerable<string?>> OfferedOnAsync(string row) =>
            [.. (await OfferedOnARowAsync(reader, HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.DrainWidget, row, English, model))
                .GetProperty("choices").EnumerateArray().Select(choice => choice.GetProperty("key").GetString())];
        Task<string> PressAsync(string row) => reader.ComposePressAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.DrainWidget, null, row, HandBuiltModel.LeftFull, "{}", English, model, s_none);

        Assert.Equal([HandBuiltModel.Drained], await OfferedOnAsync(HandBuiltModel.AsenReservoirId));
        Assert.Equal([HandBuiltModel.Drained, HandBuiltModel.LeftFull], await OfferedOnAsync(HandBuiltModel.OstraReservoirId));
        await Assert.ThrowsAsync<PageNotReadException>(() => PressAsync(HandBuiltModel.AsenReservoirId));
        Assert.Contains(HandBuiltModel.LeftFull, await PressAsync(HandBuiltModel.OstraReservoirId));
    }

    [Fact]
    public async Task A_listing_with_no_row_names_the_states_a_choice_is_offered_in()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedWithADecisionOfferedInOneState());

        var listed = JsonDocument.Parse(await reader.ListActionsAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.DrainWidget, null, null, MostRows, English, model, s_none)).RootElement;

        var choices = Assert.Single(listed.GetProperty("actionLists").EnumerateArray()).GetProperty("choices");
        Assert.False(choices[0].TryGetProperty("offeredOnlyIn", out _));
        Assert.Equal([HandBuiltModel.RunningLow], choices[1].GetProperty("offeredOnlyIn").EnumerateArray().Select(state => state.GetString()));
    }

    private const string ChangesRoute = "/api/model/promote/changes";

    private static readonly string s_asenRose = JsonSerializer.Serialize(new
    {
        records = new[]
        {
            new
            {
                record = HandBuiltModel.AsenReservoirId, comparedWith = "promotion", comparedAt = "2026-03-02T12:00:00Z", error = (string?)null,
                changes = new[] { new { thing = HandBuiltModel.AsenReservoirId, thingName = "Åsen reservoir", property = "capacity", earlierKnown = true, earlier = 100, now = 120 } },
            },
        },
    });

    private static async Task<JsonElement> ReservoirsListedAsync(ReadsAnsweredFromMemory model, string? row = null, int limit = MostRows)
    {
        using var reader = new PageReader();
        var listed = JsonDocument.Parse(await reader.ListActionsAsync(
            HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.DrainWidget, null, row, limit, English, model, s_none)).RootElement;
        return Assert.Single(listed.GetProperty("actionLists").EnumerateArray());
    }

    [Fact]
    public async Task The_rows_of_a_list_that_shows_changes_carry_what_changed_since_the_last_promotion()
    {
        var model = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedShowingChangesSincePromotion()) { PostAnswers = { [ChangesRoute] = s_asenRose } };

        var rows = (await ReservoirsListedAsync(model)).GetProperty("rows").EnumerateArray().ToList();

        var asen = Assert.Single(rows, row => row.TryGetProperty("sinceTheLastPromotion", out _));
        Assert.Equal(HandBuiltModel.AsenReservoirId, asen.GetProperty("id").GetString());
        var change = Assert.Single(asen.GetProperty("sinceTheLastPromotion").GetProperty("changes").EnumerateArray());
        Assert.Equal((100, 120), (change.GetProperty("earlier").GetInt32(), change.GetProperty("now").GetInt32()));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(HandBuiltModel.OstraReservoirId, MostRows)]
    public async Task What_changed_is_asked_once_and_only_for_the_rows_answered(string? row, int limit)
    {
        var model = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedShowingChangesSincePromotion()) { PostAnswers = { [ChangesRoute] = """{"records": []}""" } };

        var listed = await ReservoirsListedAsync(model, row, limit);

        var asked = JsonDocument.Parse(Assert.Single(model.Posted, posted => posted.Path == ChangesRoute).BodyJson).RootElement;
        Assert.Equal(
            listed.GetProperty("rows").EnumerateArray().Select(shown => shown.GetProperty("id").GetString()),
            asked.GetProperty("RecordIds").EnumerateArray().Select(record => record.GetString()));
        Assert.Equal([HandBuiltModel.Feeds], asked.GetProperty("FollowedPredicateNames").EnumerateArray().Select(predicate => predicate.GetString()));
    }

    [Fact]
    public async Task Rows_whose_changes_cannot_be_read_are_listed_with_the_reason()
    {
        var listed = await ReservoirsListedAsync(new ReadsAnsweredFromMemory(HandBuiltModel.SelectedShowingChangesSincePromotion()));

        Assert.Equal(3, listed.GetProperty("rows").GetArrayLength());
        Assert.Contains(ChangesRoute, listed.GetProperty("changesNotRead").GetString());
    }

    [Fact]
    public async Task A_list_that_shows_no_changes_asks_for_none()
    {
        var model = new ReadsAnsweredFromMemory();

        var listed = await ReservoirsListedAsync(model);

        Assert.Empty(model.Posted);
        Assert.False(listed.TryGetProperty("changesNotRead", out _));
    }

    [Fact]
    public async Task The_Things_a_widgets_own_field_is_chosen_from_are_read_once_however_many_choices_ask_it()
    {
        using var reader = new PageReader();
        var model = new ReadsAnsweredFromMemory();

        var offered = await OfferedOnARowAsync(reader, HandBuiltModel.ReservoirsToDrainPageId, HandBuiltModel.DrainWidget, HandBuiltModel.AsenReservoirId, English, model);

        Assert.Equal(3, offered.GetProperty("choices").GetArrayLength());
        Assert.All(offered.GetProperty("choices").EnumerateArray(), choice => Assert.Equal("into", Assert.Single(choice.GetProperty("asks").EnumerateArray()).GetProperty("key").GetString()));
        Assert.Single(model.Got, path => path.StartsWith($"/api/states/{HandBuiltModel.RunningLow}/things", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_sent_writes_go_out_in_order_the_post_is_reported_and_what_the_endpoint_said_is_answered()
    {
        using var reader = new PageReader();
        var writes = new WritesKeptInMemory { PressAnswer = """{"said": "A flow test is booked"}""" };
        var composed = await ComposedOnColdSpringAsync(reader, FlowTest, """{"days": "3", "reservoir": "North pond"}""");

        var answer = JsonDocument.Parse(await reader.SendPressAsync(composed.GetProperty("writes").GetRawText(), writes)).RootElement;

        Assert.Equal("A flow test is booked", answer.GetProperty("said").GetString());
        Assert.Equal(["press /api/endpoints/echo", $"stamp {ColdSpring} decidedAt"], writes.Made);
        Assert.Equal([("send a form to echo", true)], writes.Reported);
        Assert.True(DateTimeOffset.TryParse(writes.StampedAt.Single(), out _));
    }

    [Fact]
    public async Task A_refused_relate_is_answered_in_its_own_words_and_the_row_is_not_stamped()
    {
        using var reader = new PageReader();
        var writes = new WritesKeptInMemory { RelateRefusal = "The relationship already exists" };
        var composed = await ComposedOnColdSpringAsync(reader, Capped, "{}");

        var answer = JsonDocument.Parse(await reader.SendPressAsync(composed.GetProperty("writes").GetRawText(), writes)).RootElement;

        Assert.Contains("The relationship already exists", answer.GetProperty("error").GetString());
        Assert.Equal([$"relate {ColdSpring} {DecidedAs} {Capped}"], writes.Made);
    }

    [Fact]
    public async Task The_page_role_the_server_lists_its_press_tools_under_is_the_one_the_reader_finds_pages_by()
    {
        using var reader = new PageReader();

        Assert.Equal(PageRoles.Page, reader.PageRoleTheReaderUses());
    }

    private static Task<JsonElement> OfferedOnColdSpringAsync(PageReader reader, string language) =>
        OfferedOnARowAsync(reader, CatchmentsPage, Springs, ColdSpring, language, RecordedModel.OfTheCatchmentsSeed());

    private static async Task<JsonElement> OfferedOnARowAsync(PageReader reader, string page, string widget, string row, string language, IPageReads model)
    {
        var listed = JsonDocument.Parse(await reader.ListActionsAsync(page, widget, null, row, MostRows, language, model, s_none)).RootElement;
        Assert.Empty(listed.GetProperty("forms").EnumerateArray());
        return Assert.Single(listed.GetProperty("actionLists").EnumerateArray());
    }

    private static async Task<JsonElement> ListedOnTheCatchmentsPageAsync(PageReader reader) =>
        JsonDocument.Parse(await reader.ListActionsAsync(CatchmentsPage, null, null, null, MostRows, English, RecordedModel.OfTheCatchmentsSeed(), s_none)).RootElement;

    private static async Task<JsonElement> ComposedOnTheFormAsync(PageReader reader, string answersJson) =>
        JsonDocument.Parse(await reader.ComposePressAsync(
            CatchmentsPage, ReportASpring, null, null, null, answersJson, English, RecordedModel.OfTheCatchmentsSeed(), s_none)).RootElement;

    private static async Task<JsonElement> ComposedOnColdSpringAsync(PageReader reader, string choice, string answersJson) =>
        JsonDocument.Parse(await reader.ComposePressAsync(
            CatchmentsPage, Springs, null, ColdSpring, choice, answersJson, English, RecordedModel.OfTheCatchmentsSeed(), s_none)).RootElement;

    private static JsonElement ChoiceKeyed(JsonElement offered, string key) =>
        Assert.Single(offered.GetProperty("choices").EnumerateArray(), choice => choice.GetProperty("key").GetString() == key);
}
