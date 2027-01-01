using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using vos.Hypha.Tools.Pages;
using vos.Pages;
using Xunit;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Pages;

public class ThePressToolsTests
{
    private const string Springs = "Springs waiting for a decision";
    private const string ColdSpring = "d5abcde5-800f-578f-8cb8-89b66825f468";
    private const string OldSpring = "f2a57e59-064c-5215-a563-f00dc8b91d19";
    private const string DecidedAs = "ae41e56e-ac72-5396-9c35-657dcb561b1c";
    private const string Capped = "2420729f-9c3e-5e20-a37c-41bfaaea0e39";
    private const string Tapped = "bd8e352e-5658-547f-97b0-390dc939bf7f";
    private const string StampOfColdSpring = $"POST /api/things/{ColdSpring}/properties/decidedAt/facts";
    private const long StampSequenceNumber = 4711;
    private const string Reason = "The spring runs dry each August";
    private const string HandMadePage = HandMadePages.FirstPageId;
    private const string Waiting = "Waiting";
    private const string NorthPond = "00000000-0000-4000-8000-000000000301";
    private const string Spring = "700d486e-c25b-570f-8d03-838e669b3d37";
    private const string FlowOfASpring = $"%7B{Spring}%7D.flowM3PerDay";
    private const string DecidedAtOfASpring = $"%7B{Spring}%7D.decidedAt";

    private static readonly string s_catchmentsPage = MyceliumAnsweringFromTheRecording.FirstPage.GetProperty("pageId").GetString()!;

    [Fact]
    public async Task An_editor_in_a_model_with_pages_is_listed_the_tools_and_only_the_press_is_marked_as_destroying()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", ModelTakingPresses().Answer));

        var tools = (await server.Client.ListToolsAsync()).ToDictionary(tool => tool.Name, tool => tool.ProtocolTool.Annotations!);

        (await server.ListedToolNamesAsync()).Should().BeEquivalentTo(
            ["list_models", "describe_model", "find_things", "list_relationships", "walk", "get_thing", "read_property", "read_at", "read_history", "what_changed", "state_history", "list_ranges", "platform_status", "list_requests", "list_pages", "read_page", "explain", "list_actions", "press",
             "check_form", "publish_page", "list_inputs", "compare", "set_input", "set_shared_input", "reset_input",
             "create_thing", "rename_thing", "add_property", "delete_thing",
             "relate", "delete_relationship", "set_relationship_value", "delete_relationship_value", "set_range", "delete_range",
             "delete_group", "set_history_kept"]);
        tools["check_form"].ReadOnlyHint.Should().BeFalse("the server cannot know what the service does with a post");
        tools["check_form"].DestructiveHint.Should().BeFalse();
        tools["check_form"].IdempotentHint.Should().BeTrue();
        tools["check_form"].OpenWorldHint.Should().BeTrue();
        tools["list_actions"].ReadOnlyHint.Should().BeTrue();
        tools["press"].ReadOnlyHint.Should().BeFalse();
        tools["press"].DestructiveHint.Should().BeTrue();
    }

    [Fact]
    public async Task A_viewer_is_listed_the_actions_and_not_the_press()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", ModelTakingPresses().Answer));

        (await server.ListedToolNamesAsync()).Should().BeEquivalentTo(
            ["list_models", "describe_model", "find_things", "list_relationships", "walk", "get_thing", "read_property", "read_at", "read_history", "what_changed", "state_history", "list_ranges", "platform_status", "list_requests", "list_pages", "read_page", "explain", "list_actions", "list_inputs", "compare"]);
    }

    [Fact]
    public async Task The_actions_of_a_page_are_each_action_list_with_its_waiting_rows_and_choices_and_each_form_with_its_fields()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", ModelTakingPresses().Answer));

        var listed = Parsed(await server.Client.CallToolAsync("list_actions", new Dictionary<string, object?> { ["page"] = "Catchments" }));

        var springs = listed.GetProperty("actionLists").EnumerateArray().Should().ContainSingle().Subject;
        springs.GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("name").GetString()).Should().Equal("Cold spring", "Fern spring", "Rock spring");
        springs.GetProperty("choices").EnumerateArray().Should().OnlyContain(choice => choice.GetProperty("writes").GetArrayLength() > 0);
        listed.GetProperty("forms").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("asks").EnumerateArray().Select(field => field.GetProperty("key").GetString()).Should().Equal("name", "flowM3PerDay", "catchment", "seenAt");
    }

    [Fact]
    public async Task The_actions_of_a_page_show_as_many_rows_as_the_limit_and_say_how_many_more_wait()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", ModelTakingPresses().Answer));

        var springs = Parsed(await server.Client.CallToolAsync("list_actions", new Dictionary<string, object?> { ["page"] = "Catchments", ["limit"] = 1 }))
            .GetProperty("actionLists")[0];

        springs.GetProperty("rows").GetArrayLength().Should().Be(1);
        springs.GetProperty("rowsNotShown").GetInt32().Should().Be(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task A_limit_outside_what_the_server_lists_is_refused(int limit)
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", ModelTakingPresses().Answer));

        var answer = await server.Client.CallToolAsync("list_actions", new Dictionary<string, object?> { ["page"] = "Catchments", ["limit"] = limit });

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("500");
    }

    [Fact]
    public async Task Neither_tool_is_listed_where_the_model_binds_nothing_to_the_page_role()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", ModelTakingPresses(bindsThePageRole: false).Answer));

        (await server.ListedToolNamesAsync()).Should().BeEquivalentTo(
            ["list_models", "describe_model", "find_things", "list_relationships", "walk", "get_thing", "read_property", "read_at", "read_history", "what_changed", "state_history", "list_ranges", "platform_status", "list_requests", "list_pages", "read_page", "explain", "list_inputs", "compare",
             "set_input", "set_shared_input", "reset_input", "create_thing", "rename_thing", "add_property", "delete_thing",
             "relate", "delete_relationship", "set_relationship_value", "delete_relationship_value", "set_range", "delete_range",
             "delete_group", "set_history_kept"]);
    }

    [Fact]
    public async Task The_choices_a_row_is_offered_are_answered_by_their_keys_and_labels()
    {
        await using var server = await StartAsync(MyceliumFor(() => "viewer", ModelTakingPresses().Answer));

        var offered = Parsed(await server.Client.CallToolAsync("list_actions", new Dictionary<string, object?>
        {
            ["page"] = "Catchments", ["widget"] = Springs, ["row"] = "Cold spring",
        })).GetProperty("actionLists")[0];

        offered.GetProperty("choices").EnumerateArray().Select(choice => choice.GetProperty("key").GetString())
            .Should().BeEquivalentTo(["listed:0", Capped, "2ab3fd24-8196-5c5e-8007-7883d6bc293f", "listed:1", "listed:2"]);
    }

    [Fact]
    public async Task The_choices_a_row_is_offered_on_a_page_read_for_one_Thing_are_read_on_that_Things_page()
    {
        var scopes = MyceliumAnsweringFromTheRecording.FirstPage.GetProperty("scopes");
        var forOne = scopes[0].GetProperty("id").GetString()!;
        var forAnother = scopes[1].GetProperty("id").GetString()!;
        var selected = new ConcurrentQueue<string>();
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "viewer", request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/snapshots") selected.Enqueue(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            return model.Answer(request);
        }));

        var offered = Parsed(await server.Client.CallToolAsync("list_actions", new Dictionary<string, object?>
        {
            ["page"] = "Catchments", ["widget"] = Springs, ["row"] = "Cold spring", ["scope"] = scopes[0].GetProperty("name").GetString(),
        })).GetProperty("actionLists")[0];

        offered.GetProperty("choices").GetArrayLength().Should().BePositive();
        selected.Should().Contain(body => body.Contains(forOne) && !body.Contains(forAnother));
    }

    [Fact]
    public async Task A_press_previewed_answers_its_writes_and_a_digest_and_sends_nothing()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("press", Pressing(Capped)));

        previewed.GetProperty("sent").GetBoolean().Should().BeFalse();
        previewed.GetProperty("digest").GetString().Should().NotBeNullOrEmpty();
        previewed.GetProperty("composed").GetProperty("writes").EnumerateArray().Select(write => write.GetProperty("write").GetString())
            .Should().Equal("relate", "stamp");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_press_sent_without_the_digest_by_a_chat_application_that_cannot_ask_the_person_is_shown_and_not_written()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = Parsed(await server.Client.CallToolAsync("press", Pressing(Capped, preview: false)));

        answer.GetProperty("sent").GetBoolean().Should().BeFalse();
        answer.GetProperty("refusal").GetString().Should().Contain(Confirmation.DigestParameter);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_press_sent_with_the_digest_it_was_shown_relates_the_row_stamps_it_and_reports_each_write_with_the_reason()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await PressedAsync(server, Capped);

        answer.GetProperty("sent").GetBoolean().Should().BeTrue();
        model.Writes.Select(write => write.Route).Should().Equal(
            "POST /api/relationships", StampOfColdSpring);
        answer.GetProperty("sequenceNumber").GetInt64().Should().Be(StampSequenceNumber);
        JsonDocument.Parse(model.Writes[0].Body).RootElement.Should().BeEquivalentTo(JsonDocument.Parse(
            $$"""{"SubjectId":"{{ColdSpring}}","PredicateId":"{{DecidedAs}}","TargetId":"{{Capped}}"}""").RootElement, options => options.ComparingByMembers<JsonElement>());
        JsonDocument.Parse(model.Writes[1].Body).RootElement.GetProperty("Value").TryGetDateTimeOffset(out _).Should().BeTrue();
        model.Reports.Should().HaveCount(2).And.OnlyContain(report => report.Contains(QuotedInAReport(Reason)));
        model.Reports[0].Should().Contain($"relate Thing {ColdSpring} to Thing {Capped}");
        model.Reports[1].Should().Contain($"set property \\u0022decidedAt\\u0022 on Thing {ColdSpring}");
    }

    [Fact]
    public async Task A_digest_of_another_press_writes_nothing_and_shows_this_press_with_its_own_digest()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var leftAsItIs = Parsed(await server.Client.CallToolAsync("press", Pressing("2ab3fd24-8196-5c5e-8007-7883d6bc293f")));

        var answer = Parsed(await server.Client.CallToolAsync("press", Pressing(Capped, preview: false, digest: leftAsItIs.GetProperty("digest").GetString())));

        answer.GetProperty("sent").GetBoolean().Should().BeFalse();
        answer.GetProperty("digest").GetString().Should().NotBe(leftAsItIs.GetProperty("digest").GetString());
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_choice_with_its_own_service_route_is_posted_there_and_the_post_is_reported_with_the_reason()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await PressedAsync(server, "listed:1", new Dictionary<string, object> { ["days"] = 3, ["reservoir"] = "North pond" });

        answer.GetProperty("answer").GetProperty("said").GetString().Should().Be("A flow test is booked");
        model.Writes.Select(write => write.Route).Should().Equal("POST /api/endpoints/echo", StampOfColdSpring);
        JsonDocument.Parse(model.Writes[0].Body).RootElement.GetRawText().Should().Be("""{"view":"flowTest","record":"Cold spring","days":3,"reservoir":"North pond"}""");
        model.Reports[0].Should().Contain("send a form to echo").And.Contain(QuotedInAReport(Reason));
    }

    [Fact]
    public async Task A_press_that_needs_a_side_chosen_for_each_line_answers_the_lines_says_where_they_are_decided_and_stamps_nothing()
    {
        const string lines = """[{"thing":"00000000-0000-4000-8000-000000000301","thingName":"North pond","property":"depthMetres","predicate":null,"lastCopied":4,"project":3.5,"submission":5}]""";
        var model = ModelTakingPresses(refusingEndpointsWith: $$"""{"error":"Send the same request again with one choice for each line.","toChoose":{{lines}}}""");
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await PressedAsync(server, "listed:1", new Dictionary<string, object> { ["days"] = 3, ["reservoir"] = "North pond" });

        answer.GetProperty("sent").GetBoolean().Should().BeFalse();
        answer.GetProperty("toChoose").GetRawText().Should().Be(lines);
        answer.GetProperty("refusal").GetString().Should().Be(PressTools.DecidedLineByLineOnThePage)
            .And.NotContain("Send the same request again");
        model.Writes.Select(write => write.Route).Should().Equal("POST /api/endpoints/echo");
        model.Reports.Should().ContainSingle().Which.Should().Contain("send a form to echo");
    }

    [Theory]
    [InlineData("""{"error":"The spring is already tapped"}""")]
    [InlineData("""{"error":"The spring is already tapped","toChoose":[]}""")]
    [InlineData("The spring is already tapped")]
    public async Task A_press_refused_with_no_line_to_choose_fails_with_the_reason(string refusal)
    {
        var model = ModelTakingPresses(refusingEndpointsWith: refusal);
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var answers = new Dictionary<string, object> { ["days"] = 3, ["reservoir"] = "North pond" };
        var digest = await DigestOfAsync(server, "listed:1", answers);

        var answer = await server.Client.CallToolAsync("press", Pressing("listed:1", preview: false, digest: digest, answers: answers));

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("The spring is already tapped");
    }

    [Fact]
    public async Task A_press_to_a_platform_route_that_is_not_listed_is_not_sent_the_row_is_not_stamped_and_the_answer_names_the_route()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await server.Client.CallToolAsync("press", Pressing("listed:2", preview: false, digest: await DigestOfAsync(server, "listed:2")));

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("/api/operator-activity");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_listed_choice_in_the_place_of_a_Thing_the_model_offers_relates_the_row_to_that_Thing_and_stamps_it()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await PressedAsync(server, "listed:0");

        answer.GetProperty("sent").GetBoolean().Should().BeTrue();
        model.Writes.Select(write => write.Route).Should().Equal("POST /api/relationships", StampOfColdSpring);
        JsonDocument.Parse(model.Writes[0].Body).RootElement.GetProperty("TargetId").GetString().Should().Be(Tapped);
    }

    [Fact]
    public async Task A_forms_press_previewed_answers_its_post_and_a_digest_and_sends_nothing()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("press", PressingTheForm(MossSpring())));

        previewed.GetProperty("sent").GetBoolean().Should().BeFalse();
        previewed.GetProperty("digest").GetString().Should().NotBeNullOrEmpty();
        previewed.GetProperty("composed").GetProperty("writes").GetRawText().Should().Be(
            """[{"write":"post","via":"echo","body":{"view":"reportSpring","name":"Moss spring","flowM3PerDay":4.5,"catchment":"Upper terrace"}}]""");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_forms_press_sent_with_the_digest_it_was_shown_posts_the_form_and_reports_the_post_with_the_reason()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var digest = Parsed(await server.Client.CallToolAsync("press", PressingTheForm(MossSpring()))).GetProperty("digest").GetString();

        var answer = Parsed(await server.Client.CallToolAsync("press", PressingTheForm(MossSpring(), preview: false, digest: digest)));

        answer.GetProperty("sent").GetBoolean().Should().BeTrue();
        answer.TryGetProperty("sequenceNumber", out _).Should().BeFalse("a press that only posts makes no write whose answer carries a sequence number");
        model.Writes.Should().ContainSingle().Which.Should().Be(
            ("POST /api/endpoints/echo", """{"view":"reportSpring","name":"Moss spring","flowM3PerDay":4.5,"catchment":"Upper terrace"}"""));
        model.Reports.Should().ContainSingle().Which.Should().Contain("send a form to echo").And.Contain(QuotedInAReport(Reason));
    }

    [Fact]
    public async Task A_forms_press_sent_without_the_digest_is_shown_and_not_posted()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = Parsed(await server.Client.CallToolAsync("press", PressingTheForm(MossSpring(), preview: false)));

        answer.GetProperty("sent").GetBoolean().Should().BeFalse();
        answer.GetProperty("refusal").GetString().Should().Contain(Confirmation.DigestParameter);
        model.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("name", null, "\"name\"")]
    [InlineData("catchment", "A catchment the model does not hold", "\"A catchment the model does not hold\"")]
    public async Task A_forms_press_with_a_required_field_missing_or_an_option_its_field_does_not_offer_is_refused_and_nothing_is_posted(
        string field, string? answered, string named)
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var answers = MossSpring();
        if (answered is null) answers.Remove(field);
        else answers[field] = answered;

        var answer = await server.Client.CallToolAsync("press", PressingTheForm(answers, preview: false));

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain(named);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_forms_check_posts_the_fields_under_the_checks_act_and_answers_what_the_service_said()
    {
        var model = ModelTakingPresses();
        var called = new ConcurrentQueue<(string Method, string Path)>();
        await using var server = await StartAsync(Recorded(MyceliumFor(() => "editor", model.Answer), called));

        var answer = Parsed(await server.Client.CallToolAsync("check_form", CheckingTheForm(MossSpring())));

        answer.GetProperty("said").GetString().Should().Be("A flow test is booked");
        model.Writes.Should().ContainSingle().Which.Should().Be(
            ("POST /api/endpoints/echo", """{"view":"checkSpring","name":"Moss spring","flowM3PerDay":4.5,"catchment":"Upper terrace"}"""));
        model.Reports.Should().BeEmpty("a check writes nothing to the model");
        EveryRouteIsStatedByAToolOrExcludedForAReasonTests.CallsNotStated("check_form", called).Should().BeEmpty();
    }

    [Fact]
    public async Task A_forms_check_with_a_required_field_missing_is_refused_and_nothing_is_posted()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var answers = MossSpring();
        answers.Remove("name");

        var answer = await server.Client.CallToolAsync("check_form", CheckingTheForm(answers));

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("\"name\"");
        model.Writes.Should().BeEmpty();
    }

    private static Dictionary<string, object?> CheckingTheForm(Dictionary<string, object> answers) =>
        new() { ["page"] = s_catchmentsPage, ["widget"] = "Report a spring", ["answers"] = answers };

    [Fact]
    public async Task A_press_on_a_row_already_decided_writes_nothing_and_says_what_was_decided()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Pressing(Capped, preview: false);
        arguments["row"] = "Old spring";

        var answer = await server.Client.CallToolAsync("press", arguments);

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("Old spring").And.Contain("already decided").And.Contain("capped");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_press_given_a_rows_identifier_reads_that_one_row_and_not_the_list()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", ModelTakingPresses().Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("press", Pressing(Capped)));

        previewed.GetProperty("composed").GetProperty("row").GetProperty("id").GetString().Should().Be(ColdSpring);
        StateReads(server).Should().Equal($"/api/states/SpringAwaitingDecision/things?type={Spring}&thing={ColdSpring}&properties={FlowOfASpring}");
    }

    [Fact]
    public async Task A_press_given_a_decided_rows_identifier_says_what_was_decided_reading_that_one_decided_row()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Pressing(Capped, preview: false);
        arguments["row"] = OldSpring;

        var answer = await server.Client.CallToolAsync("press", arguments);

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("Old spring").And.Contain("already decided").And.Contain("capped");
        StateReads(server).Should().Equal(
            $"/api/states/SpringAwaitingDecision/things?type={Spring}&thing={OldSpring}&properties={FlowOfASpring}",
            $"/api/states/SpringDecided/things?type={Spring}&thing={OldSpring}&properties={DecidedAtOfASpring}");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_press_given_an_identifier_in_neither_list_is_refused_without_reading_either_list_whole()
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Pressing(Capped, preview: false);
        arguments["row"] = NorthPond;

        var answer = await server.Client.CallToolAsync("press", arguments);

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("lists no row").And.Contain(NorthPond);
        StateReads(server).Should().Equal(
            $"/api/states/SpringAwaitingDecision/things?type={Spring}&thing={NorthPond}&properties={FlowOfASpring}",
            $"/api/states/SpringDecided/things?type={Spring}&thing={NorthPond}&properties={DecidedAtOfASpring}");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_press_given_a_rows_name_reads_the_whole_list()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", ModelTakingPresses().Answer));
        var arguments = Pressing(Capped);
        arguments["row"] = "Cold spring";

        var previewed = Parsed(await server.Client.CallToolAsync("press", arguments));

        previewed.GetProperty("composed").GetProperty("row").GetProperty("id").GetString().Should().Be(ColdSpring);
        StateReads(server).Should().Equal($"/api/states/SpringAwaitingDecision/things?type={Spring}&properties={FlowOfASpring}");
    }

    // Without a cap the same press asks for the one row, so the whole read under a cap is the cap's doing.
    [Theory]
    [InlineData(null, true)]
    [InlineData(5, false)]
    public async Task A_press_by_identifier_on_a_list_with_a_cap_reads_the_list_whole(int? limit, bool asksForTheOneRow)
    {
        var model = new HandMadeModelTakingPresses(new JsonObject { ["label"] = "Open", ["act"] = "open", ["via"] = "gates" }, limit: limit);
        await using var server = await StartAsync(MyceliumFor(() => "admin", model.Answer));

        var answer = await server.Client.CallToolAsync("press", WithPreview(HandMadePress(digest: null)));

        answer.IsError.Should().NotBe(true, TextOf(answer));
        StateReads(server).Should().ContainSingle()
            .Which.Contains($"thing={NorthPond}", StringComparison.Ordinal).Should().Be(asksForTheOneRow);
    }

    [Theory]
    [InlineData("press")]
    [InlineData("list_actions")]
    public async Task A_page_the_model_does_not_hold_is_refused_saying_a_page_the_platform_declares_is_worked_in_the_console(string tool)
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Pressing(Capped, preview: false);
        arguments["page"] = "A page the model does not hold";
        if (tool == "list_actions") arguments = new Dictionary<string, object?> { ["page"] = arguments["page"] };

        var answer = await server.Client.CallToolAsync(tool, arguments);

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("\"A page the model does not hold\"").And.Contain("A page the platform declares is not a Thing of the model");
        model.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task A_press_with_no_reason_is_refused_before_anything_is_read(string? reason)
    {
        var model = ModelTakingPresses();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Pressing(Capped);
        arguments["reason"] = reason;

        var answer = await server.Client.CallToolAsync("press", arguments);

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("reason");
        model.Selections.Should().Be(0);
    }

    [Fact]
    public async Task A_reason_longer_than_the_limit_is_refused()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", ModelTakingPresses().Answer));
        var arguments = Pressing(Capped);
        arguments["reason"] = new string('a', 501);

        (await server.Client.CallToolAsync("press", arguments)).IsError.Should().BeTrue();
    }

    [Fact]
    public async Task A_reason_at_the_limit_with_spaces_around_it_is_taken()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", ModelTakingPresses().Answer));
        var arguments = Pressing(Capped);
        arguments["reason"] = "  " + new string('a', ActivityReport.LongestReason) + "  ";

        var answer = await server.Client.CallToolAsync("press", arguments);
        answer.IsError.Should().NotBe(true, TextOf(answer));
    }

    [Fact]
    public async Task A_report_Mycelium_does_not_take_does_not_fail_the_press()
    {
        var model = ModelTakingPresses(takingReports: false);
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await PressedAsync(server, Capped);

        answer.GetProperty("sent").GetBoolean().Should().BeTrue();
        answer.GetProperty("reported").GetBoolean().Should().BeFalse();
        model.Writes.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_write_Mycelium_refuses_fails_the_press_and_nothing_after_it_is_sent()
    {
        var model = ModelTakingPresses(takingWrites: false);
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await server.Client.CallToolAsync("press", Pressing(Capped, preview: false, digest: await DigestOfAsync(server, Capped)));

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("nothing after the refused write was sent");
        model.Writes.Select(write => write.Route).Should().Equal("POST /api/relationships");
    }

    [Fact]
    public async Task A_choice_that_asks_a_secret_is_refused_and_the_secret_is_neither_sent_nor_shown()
    {
        var choice = new JsonObject
        {
            ["label"] = "Set the gate code", ["act"] = "setCode", ["via"] = "gates",
            ["asks"] = new JsonArray(new JsonObject { ["key"] = "gateCode", ["label"] = "Code", ["kind"] = "secret" }),
        };
        var model = new HandMadeModelTakingPresses(choice);
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await server.Client.CallToolAsync("press", new Dictionary<string, object?>
        {
            ["page"] = HandMadePage, ["widget"] = HandMadeModelTakingPresses.Widget, ["row"] = NorthPond, ["choice"] = "listed:0",
            ["answers"] = new Dictionary<string, object> { ["gateCode"] = "4711-never-shown" }, ["reason"] = Reason, ["preview"] = false,
        });

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("secret");
        server.SentToTheChatApplication.Should().NotContain("4711-never-shown");
        model.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/api/model")]
    [InlineData("/api/mycelium/shutdown")]
    [InlineData("/api/auth/administration")]
    [InlineData("/api/endpoints/../model")]
    [InlineData("//elsewhere.example/api/endpoints/gates")]
    [InlineData("../../model")]
    public async Task A_choice_whose_route_is_off_the_list_is_never_posted_to(string via)
    {
        var model = new HandMadeModelTakingPresses(new JsonObject { ["label"] = "Open", ["act"] = "open", ["via"] = via });
        await using var server = await StartAsync(MyceliumFor(() => "admin", model.Answer));

        var answer = await server.Client.CallToolAsync("press", HandMadePress(await HandMadeDigestAsync(server)));

        answer.IsError.Should().BeTrue();
        model.Writes.Should().BeEmpty();
        server.Mycelium.Requests.Should().OnlyContain(request => request.RequestUri!.Host == new Uri(MyceliumUrl).Host);
    }

    [Fact]
    public async Task A_choice_whose_route_is_a_service_endpoint_is_posted_to()
    {
        var model = new HandMadeModelTakingPresses(new JsonObject { ["label"] = "Open", ["act"] = "open", ["via"] = "gates" });
        await using var server = await StartAsync(MyceliumFor(() => "admin", model.Answer));

        var answer = await server.Client.CallToolAsync("press", HandMadePress(await HandMadeDigestAsync(server)));

        answer.IsError.Should().NotBe(true, TextOf(answer));
        model.Writes.Select(write => write.Route).Should().Equal("POST /api/endpoints/gates");
    }

    [Fact]
    public async Task A_press_whose_stamp_names_no_identifier_sends_none_of_its_writes()
    {
        var model = new HandMadeModelTakingPresses(new JsonObject { ["label"] = "Open", ["act"] = "open", ["via"] = "gates" }, rowId: "../model", stamps: "openedAt");
        await using var server = await StartAsync(MyceliumFor(() => "admin", model.Answer));

        var arguments = HandMadePress(digest: null);
        arguments["row"] = "../model";
        arguments["confirm_digest"] = Parsed(await server.Client.CallToolAsync("press", WithPreview(arguments))).GetProperty("digest").GetString();
        var answer = await server.Client.CallToolAsync("press", arguments);

        answer.IsError.Should().BeTrue();
        model.Writes.Should().BeEmpty("a press is checked whole before any of its writes is sent");
        TextOf(answer).Should().Contain("\"../model\"");
    }

    [Fact]
    public async Task A_preview_of_a_press_that_would_not_be_sent_says_why()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", ModelTakingPresses().Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("press", Pressing("listed:2")));

        previewed.GetProperty("wouldNotBeSent").GetString().Should().Contain("/api/operator-activity");
    }

    [Fact]
    public void The_press_tools_are_listed_under_the_role_the_reader_finds_pages_by() =>
        PageRoles.Page.Should().Be("a18768bc-b4e7-513c-864f-842d674c1858");

    // A report's description is itself sent as JSON, which writes the quotes around the reason as ".
    [Fact]
    public async Task Each_call_an_agreed_press_makes_reaches_a_route_the_tool_states()
    {
        var model = ModelTakingPresses();
        var called = new ConcurrentQueue<(string Method, string Path)>();
        await using var server = await StartAsync(Recorded(MyceliumFor(() => "editor", model.Answer), called));
        var digest = Parsed(await server.Client.CallToolAsync("press", PressingTheForm(MossSpring()))).GetProperty("digest").GetString();

        await server.Client.CallToolAsync("press", PressingTheForm(MossSpring(), preview: false, digest: digest));

        model.Reports.Should().ContainSingle();
        EveryRouteIsStatedByAToolOrExcludedForAReasonTests.CallsNotStated("press", called).Should().BeEmpty();
    }

    private static string QuotedInAReport(string text) => $"\\u0022{text}\\u0022";

    private static Dictionary<string, object?> Pressing(
        string choice, bool preview = true, string? digest = null, Dictionary<string, object>? answers = null)
    {
        var arguments = new Dictionary<string, object?>
        {
            ["page"] = s_catchmentsPage, ["widget"] = Springs, ["row"] = ColdSpring, ["choice"] = choice, ["reason"] = Reason, ["preview"] = preview,
        };
        if (answers is not null) arguments["answers"] = answers;
        if (digest is not null) arguments[Confirmation.DigestParameter] = digest;
        return arguments;
    }

    private static Dictionary<string, object> MossSpring() =>
        new() { ["name"] = "Moss spring", ["flowM3PerDay"] = 4.5, ["catchment"] = "Upper terrace" };

    private static Dictionary<string, object?> PressingTheForm(Dictionary<string, object> answers, bool preview = true, string? digest = null)
    {
        var arguments = new Dictionary<string, object?>
        {
            ["page"] = s_catchmentsPage, ["widget"] = "Report a spring", ["answers"] = answers, ["reason"] = Reason, ["preview"] = preview,
        };
        if (digest is not null) arguments[Confirmation.DigestParameter] = digest;
        return arguments;
    }

    private static async Task<string> DigestOfAsync(ServerUnderTest server, string choice, Dictionary<string, object>? answers = null) =>
        Parsed(await server.Client.CallToolAsync("press", Pressing(choice, answers: answers))).GetProperty("digest").GetString()!;

    private static async Task<JsonElement> PressedAsync(ServerUnderTest server, string choice, Dictionary<string, object>? answers = null)
    {
        var digest = await DigestOfAsync(server, choice, answers);
        return Parsed(await server.Client.CallToolAsync("press", Pressing(choice, preview: false, digest: digest, answers: answers)));
    }

    private static Dictionary<string, object?> HandMadePress(string? digest)
    {
        var arguments = new Dictionary<string, object?>
        {
            ["page"] = HandMadePage, ["widget"] = HandMadeModelTakingPresses.Widget, ["row"] = NorthPond, ["choice"] = "listed:0",
            ["reason"] = Reason, ["preview"] = false,
        };
        if (digest is not null) arguments[Confirmation.DigestParameter] = digest;
        return arguments;
    }

    private static Dictionary<string, object?> WithPreview(Dictionary<string, object?> arguments) =>
        new(arguments) { ["preview"] = true, [Confirmation.DigestParameter] = null };

    private static async Task<string> HandMadeDigestAsync(ServerUnderTest server) =>
        Parsed(await server.Client.CallToolAsync("press", WithPreview(HandMadePress(digest: null)))).GetProperty("digest").GetString()!;

    private static List<string> StateReads(ServerUnderTest server) =>
        [.. server.Mycelium.Requests
            .Where(request => request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath.StartsWith("/api/states/", StringComparison.Ordinal))
            .Select(request => request.RequestUri!.PathAndQuery)];

    // Stands in for the platform's `thing` field: the named Thing of the list the rest of the request asks for, or none.
    private static HttpResponseMessage OneThingOf(Uri asked, string thing)
    {
        var rest = asked.Query.TrimStart('?').Split('&').Where(part => part != $"thing={thing}");
        var whole = MyceliumAnsweringFromTheRecording.Answer(
            new HttpRequestMessage(HttpMethod.Get, new UriBuilder(asked) { Query = string.Join('&', rest) }.Uri));
        if (!whole.IsSuccessStatusCode) return whole;
        var list = JsonNode.Parse(whole.Content.ReadAsStringAsync().GetAwaiter().GetResult())!.AsObject();
        var kept = list["Things"]!.AsArray()
            .Where(member => string.Equals(member!["Id"]!.GetValue<string>(), thing, StringComparison.OrdinalIgnoreCase))
            .Select(member => member!.DeepClone());
        list["Things"] = new JsonArray(kept.ToArray());
        return Json(list.ToJsonString());
    }

    private static string? ThingAskedAbout(Uri asked) =>
        asked.Query.TrimStart('?').Split('&').FirstOrDefault(part => part.StartsWith("thing=", StringComparison.Ordinal))?["thing=".Length..];

    private static JsonElement Parsed(CallToolResult result)
    {
        result.IsError.Should().NotBe(true, TextOf(result));
        return JsonDocument.Parse(TextOf(result)).RootElement;
    }

    private static RecordedModelTakingPresses ModelTakingPresses(
        bool bindsThePageRole = true, bool takingReports = true, bool takingWrites = true, string? refusingEndpointsWith = null) =>
        new(bindsThePageRole, takingReports, takingWrites, refusingEndpointsWith);

    private sealed class RecordedModelTakingPresses(bool bindsThePageRole, bool takingReports, bool takingWrites, string? refusingEndpointsWith)
    {
        public List<(string Route, string Body)> Writes { get; } = [];
        public List<string> Reports { get; } = [];
        public int Selections { get; private set; }

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";
            if (path == "/api/snapshots") Selections++;
            if (request.Method == HttpMethod.Get && path == "/api/things" && request.RequestUri.Query.Contains("boundBy=" + PageRoles.Page))
                return bindsThePageRole ? Json($$"""{"Id":"{{PageRoles.Page}}","Name":"Page"}""") : new HttpResponseMessage(HttpStatusCode.NotFound);
            if (path == "/api/operator-activity")
            {
                Reports.Add(body);
                return takingReports ? new HttpResponseMessage(HttpStatusCode.Accepted) : Json("""{"error":"Not taken"}""", HttpStatusCode.Forbidden);
            }
            if (path == "/api/relationships" && request.Method == HttpMethod.Post)
            {
                Writes.Add(($"POST {path}", body));
                return takingWrites
                    ? Json("""{"Id":"00000000-0000-4000-9000-000000009999"}""")
                    : Json("""{"error":"This key may not relate these Things"}""", HttpStatusCode.Forbidden);
            }
            if (request.Method == HttpMethod.Post && path.EndsWith("/facts", StringComparison.Ordinal))
            {
                Writes.Add(($"POST {path}", body));
                return Json($$"""{"sequenceNumber":{{StampSequenceNumber}},"value":null}""", HttpStatusCode.Created);
            }
            if (request.Method == HttpMethod.Put || (request.Method == HttpMethod.Post && path.StartsWith("/api/endpoints/", StringComparison.Ordinal)))
            {
                Writes.Add(($"{request.Method} {path}", body));
                if (refusingEndpointsWith is not null) return Json(refusingEndpointsWith, HttpStatusCode.Conflict);
                return Json(path.StartsWith("/api/endpoints/", StringComparison.Ordinal) ? """{"said":"A flow test is booked"}""" : $$"""{"Id":"{{ColdSpring}}"}""");
            }
            if (request.Method == HttpMethod.Get && ThingAskedAbout(request.RequestUri) is { } thing)
                return OneThingOf(request.RequestUri, thing);
            return MyceliumAnsweringFromTheRecording.Answer(request);
        }
    }

    private sealed class HandMadeModelTakingPresses(JsonObject choice, string rowId = NorthPond, string? stamps = null, int? limit = null)
    {
        public const string Widget = "Gates to the reservoirs";

        public List<(string Route, string Body)> Writes { get; } = [];

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == "/api/things" && request.RequestUri.Query.Contains("boundBy=" + PageRoles.Page))
                return Json($$"""{"Id":"{{PageRoles.Page}}","Name":"Page"}""");
            if (path == "/api/snapshots") return Json($$"""{"watermark":1,"snapshot":{{Selection()}}}""");
            if (path == $"/api/states/{Waiting}/things")
                return Json(JsonSerializer.Serialize(new { StateName = Waiting, Things = new[] { new { Id = rowId, Name = "North pond" } } }));
            if (path == "/api/operator-activity") return new HttpResponseMessage(HttpStatusCode.Accepted);
            if (request.Method != HttpMethod.Get)
            {
                Writes.Add(($"{request.Method} {path}", request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? ""));
                return Json("{}");
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private string Selection()
        {
            var writes = new JsonObject { ["choices"] = new JsonArray(choice.DeepClone()) };
            if (stamps is not null) writes["stamps"] = stamps;
            var rows = new JsonObject { ["kind"] = "stateList", ["state"] = Waiting };
            if (limit is not null) rows["limit"] = limit;
            var description = new JsonObject
            {
                ["title"] = "Gates",
                ["sections"] = new JsonArray(new JsonObject
                {
                    ["widgets"] = new JsonArray(new JsonObject
                    {
                        ["type"] = "action", ["title"] = Widget,
                        ["rows"] = rows,
                        ["writes"] = writes,
                    }),
                }),
            };
            return HandMadePages.Selection((HandMadePage, "Gates", description.ToJsonString()));
        }
    }
}
