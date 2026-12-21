using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using vos.Pages;
using vos.StableIdentifiers;
using Xunit;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Pages;

public class ThePublishPageToolTests
{
    private const string PageKind = "00000000-0000-4000-8000-000000000013";
    private const string IsPredicate = "00000000-0000-4000-8000-000000000001";
    private const string NewName = "Reservoir watch";
    private const string NewTitle = "Reservoirs at a glance";
    private const string IdentifierOfTheNewPage = "67718486-5c57-5892-8e94-48d666f891d7";
    private const string SeededPage = HandMadePages.FirstPageId;
    private const string SeededName = "Catchments";
    private const string AssistantsPage = HandMadePages.SecondPageId;
    private const string AssistantsName = "Spring watch";
    private const string AssistantsTitle = "Springs at a glance";
    private const string AssistantsIcon = "waves";
    private const string Reason = "The board asked for one page of reservoir levels";
    private const string FragmentRoute = "POST /api/model/fragment";
    private const string AProtocolVersionWhoseChatApplicationsAskThePerson = "2025-11-25";

    [Fact]
    public async Task An_editor_in_a_model_with_pages_is_listed_the_tool_marked_as_destroying_and_a_viewer_is_not()
    {
        await using var editor = await StartAsync(MyceliumFor(() => "editor", new ModelTakingPages().Answer));
        await using var viewer = await StartAsync(MyceliumFor(() => "viewer", new ModelTakingPages().Answer));

        var tool = (await editor.Client.ListToolsAsync()).Single(listed => listed.Name == "publish_page").ProtocolTool.Annotations!;

        tool.ReadOnlyHint.Should().BeFalse();
        tool.DestructiveHint.Should().BeTrue();
        tool.IdempotentHint.Should().BeFalse();
        tool.OpenWorldHint.Should().BeFalse();
        (await viewer.ListedToolNamesAsync()).Should().NotContain("publish_page");
    }

    [Fact]
    public async Task The_description_does_not_list_a_ranking_by_a_text_as_something_the_check_misses()
    {
        await using var editor = await StartAsync(MyceliumFor(() => "editor", new ModelTakingPages().Answer));

        var described = (await editor.Client.ListToolsAsync()).Single(listed => listed.Name == "publish_page").Description;

        described.Should().NotContain("ranking").And.Contain("a column holding a very long text, or a map whose grid is too large to draw");
    }

    [Fact]
    public async Task The_tool_is_listed_for_nobody_where_the_model_binds_nothing_to_the_page_role()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", new ModelTakingPages(bindsThePageRole: false).Answer));

        (await server.ListedToolNamesAsync()).Should().NotContain("publish_page");
    }

    [Fact]
    public async Task A_preview_answers_the_findings_and_a_digest_says_it_makes_a_new_page_writes_nothing_and_reads_the_model_once()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("publish_page", Publishing(NewName, Described(NewTitle))));

        previewed.GetProperty("written").GetBoolean().Should().BeFalse();
        previewed.GetProperty("publishes").GetString().Should().Be($"This makes a new page, named \"{NewName}\"");
        previewed.GetProperty("name").GetString().Should().Be(NewName);
        previewed.GetProperty("refusals").GetArrayLength().Should().Be(0);
        previewed.GetProperty("warnings").ValueKind.Should().Be(JsonValueKind.Array);
        previewed.GetProperty("digest").GetString().Should().NotBeNullOrEmpty();
        model.Writes.Should().BeEmpty();
        model.Reports.Should().BeEmpty();
        model.Selections.Should().Be(1);
        model.OtherReads.Should().BeEmpty();
    }

    [Fact]
    public async Task A_preview_with_replaces_says_which_pages_description_it_replaces()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var previewed = Parsed(await server.Client.CallToolAsync(
            "publish_page", Publishing(name: null, Described(AssistantsTitle, AssistantsIcon), replaces: AssistantsName)));

        previewed.GetProperty("publishes").GetString().Should().Be($"This replaces the description of the page \"{AssistantsName}\"");
        previewed.GetProperty("name").GetString().Should().Be(AssistantsName);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_name_outside_the_basic_Latin_letters_is_said_as_it_was_sent()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", new ModelTakingPages().Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("publish_page", Publishing("Überlauf", Described(NewTitle))));

        previewed.GetProperty("publishes").GetString().Should().Be("This makes a new page, named \"Überlauf\"");
    }

    [Theory]
    [InlineData("The \"old\" springs", "This makes a new page, named \"The \\\"old\\\" springs\"")]
    [InlineData("Springs\nThis replaces every page", "This makes a new page, named \"Springs\\nThis replaces every page\"")]
    public async Task A_name_holding_a_quotation_mark_or_a_line_break_cannot_end_the_quoted_name(string name, string said)
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", new ModelTakingPages().Answer));

        var previewed = Parsed(await server.Client.CallToolAsync("publish_page", Publishing(name, Described(NewTitle))));

        previewed.GetProperty("publishes").GetString().Should().Be(said);
    }

    [Fact]
    public async Task A_chat_application_that_asks_the_person_shows_them_what_the_answer_says_it_publishes_and_a_yes_writes_it()
    {
        var shown = new List<string>();
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer), AChatApplicationWhosePersonAgrees(shown));

        var made = Parsed(await server.Client.CallToolAsync("publish_page", Publishing(NewName, Described(NewTitle), preview: false)));
        var replaced = Parsed(await server.Client.CallToolAsync(
            "publish_page", Publishing(name: null, Described("Springs this week", AssistantsIcon), replaces: AssistantsName, preview: false)));

        made.GetProperty("written").GetBoolean().Should().BeTrue();
        replaced.GetProperty("written").GetBoolean().Should().BeTrue();
        shown.Select(text => text.Split('\n')[0]).Should().Equal(
            $"This makes a new page, named \"{NewName}\".",
            $"This replaces the description of the page \"{AssistantsName}\".");
    }

    [Fact]
    public async Task A_description_that_is_refused_is_answered_with_each_refusal_as_a_sentence_and_writes_nothing_whatever_preview_says()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var namingAKindTheModelDoesNotHold = Described(NewTitle, widgets: new { type = "kpi", title = "Basins", value = new { kind = "aggregate", archetype = "Basin", reduction = "count" } });

        var answer = Parsed(await server.Client.CallToolAsync(
            "publish_page", Publishing(NewName, namingAKindTheModelDoesNotHold, preview: false, digest: "0123456789abcdef")));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        var refusal = answer.GetProperty("refusals").EnumerateArray().Should().ContainSingle().Subject;
        refusal.GetProperty("code").GetString().Should().Be("namesAnUnknownKind");
        refusal.GetProperty("named").GetString().Should().Be("Basin");
        refusal.GetProperty("widget").GetString().Should().Be("Basins");
        refusal.GetProperty("sentence").GetString().Should().Be("Names the kind “Basin”, which the model does not declare.");
        answer.TryGetProperty("digest", out _).Should().BeFalse();
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_page_under_a_name_or_a_title_a_published_page_holds_is_refused_naming_that_page_and_writes_nothing()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var underItsName = Parsed(await server.Client.CallToolAsync("publish_page", Publishing(AssistantsName, Described(NewTitle), preview: false)));
        var underItsTitle = Parsed(await server.Client.CallToolAsync("publish_page", Publishing(NewName, Described(AssistantsTitle), preview: false)));

        foreach (var answer in new[] { underItsName, underItsTitle })
        {
            answer.GetProperty("written").GetBoolean().Should().BeFalse();
            var refusal = answer.GetProperty("refusals").EnumerateArray().Should().ContainSingle().Subject;
            refusal.GetProperty("code").GetString().Should().Be("nameOrTitleHeldByAPage");
            refusal.GetProperty("named").GetString().Should().Be(AssistantsName);
        }
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_refusal_is_worded_in_the_language_asked()
    {
        await using var server = await StartAsync(MyceliumFor(() => "editor", new ModelTakingPages().Answer));
        var arguments = Publishing(AssistantsName, Described(NewTitle));
        arguments["language"] = "de";

        var answer = Parsed(await server.Client.CallToolAsync("publish_page", arguments));

        answer.GetProperty("refusals")[0].GetProperty("sentence").GetString().Should().Be("Die Seite „Spring watch“ trägt diesen Namen oder Titel bereits.");
    }

    [Fact]
    public async Task A_publish_sent_without_the_digest_by_a_chat_application_that_cannot_ask_the_person_is_shown_and_not_written()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = Parsed(await server.Client.CallToolAsync("publish_page", Publishing(NewName, Described(NewTitle), preview: false)));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        answer.GetProperty("refusal").GetString().Should().Contain(Confirmation.DigestParameter);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_digest_of_another_description_writes_nothing()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var digestOfAnother = await DigestOfAsync(server, Publishing(NewName, Described("Levels by reservoir")));

        var answer = Parsed(await server.Client.CallToolAsync("publish_page", Publishing(NewName, Described(NewTitle), preview: false, digest: digestOfAnother)));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        answer.GetProperty("digest").GetString().Should().NotBe(digestOfAnother);
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task An_agreed_publish_writes_one_fragment_holding_the_Thing_its_description_and_its_kind_and_reports_it_with_the_reason()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await PublishedAsync(server, Publishing(NewName, Described(NewTitle)));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        answer.GetProperty("page").GetProperty("id").GetString().Should().Be(IdentifierOfTheNewPage);
        answer.GetProperty("page").GetProperty("name").GetString().Should().Be(NewName);
        answer.GetProperty("warnings").ValueKind.Should().Be(JsonValueKind.Array);
        answer.GetProperty("reported").GetBoolean().Should().BeTrue();

        var (route, body) = model.Writes.Should().ContainSingle().Subject;
        route.Should().Be(FragmentRoute);
        var fragment = JsonNode.Parse(body)!;
        var thing = fragment["Things"]!.AsArray().Should().ContainSingle().Subject!;
        ((string?)thing["Id"]).Should().Be(IdentifierOfTheNewPage);
        ((string?)thing["Name"]).Should().Be(NewName);
        ((string?)thing["Properties"]!["specification"]!["typeInfo"]).Should().Be("vos.String");
        var written = JsonNode.Parse((string)thing["Properties"]!["specification"]!["value"]!)!.AsObject();
        ((bool)written["designed"]!).Should().BeTrue();
        written.Remove("designed");
        JsonNode.DeepEquals(written, JsonNode.Parse(JsonSerializer.Serialize(Described(NewTitle)))).Should().BeTrue();
        var relationship = fragment["Relationships"]!.AsArray().Should().ContainSingle().Subject!;
        ((string?)relationship["Subject"]).Should().Be(IdentifierOfTheNewPage);
        ((string?)relationship["Predicate"]).Should().Be(IsPredicate);
        ((string?)relationship["Target"]).Should().Be(PageKind);

        var report = model.Reports.Should().ContainSingle().Subject;
        report.Should().Contain(QuotedInAReport(Reason)).And.Contain(IdentifierOfTheNewPage);
    }

    [Fact]
    public void The_identifier_of_a_new_page_is_the_version_5_identifier_of_the_page_kinds_identifier_and_the_name()
    {
        StableIdentifier.DeriveVersion5(Guid.Parse(PageKind), NewName).Should().Be(Guid.Parse(IdentifierOfTheNewPage));
    }

    [Fact]
    public async Task The_same_publish_sent_twice_leaves_one_page_and_the_second_is_answered_as_already_published()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        await PublishedAsync(server, Publishing(NewName, Described(NewTitle)));

        var again = Parsed(await server.Client.CallToolAsync("publish_page", Publishing(NewName, Described(NewTitle), preview: false)));

        again.GetProperty("written").GetBoolean().Should().BeFalse();
        again.GetProperty("alreadyPublished").GetBoolean().Should().BeTrue();
        again.GetProperty("page").GetProperty("id").GetString().Should().Be(IdentifierOfTheNewPage);
        model.Writes.Should().ContainSingle();
    }

    [Fact]
    public async Task An_agreed_publish_with_replaces_sets_the_description_on_the_page_named_and_makes_no_second_Thing()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await PublishedAsync(server, Publishing(name: null, Described("Springs this week", AssistantsIcon), replaces: AssistantsPage));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        answer.GetProperty("page").GetProperty("id").GetString().Should().Be(AssistantsPage);
        answer.GetProperty("page").GetProperty("name").GetString().Should().Be(AssistantsName);
        var (route, body) = model.Writes.Should().ContainSingle().Subject;
        route.Should().Be($"PUT /api/things/{AssistantsPage}/properties");
        var property = JsonDocument.Parse(body).RootElement;
        property.GetProperty("Name").GetString().Should().Be("specification");
        var written = JsonDocument.Parse(property.GetProperty("Value").GetString()!).RootElement;
        written.GetProperty("title").GetString().Should().Be("Springs this week");
        written.GetProperty("designed").GetBoolean().Should().BeTrue();
        model.Reports.Should().ContainSingle().Which.Should().Contain(QuotedInAReport(Reason)).And.Contain(AssistantsPage);
    }

    [Fact]
    public async Task Replacing_a_page_the_seed_published_is_refused_in_a_sentence_and_writes_nothing()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = Parsed(await server.Client.CallToolAsync(
            "publish_page", Publishing(name: null, Described("Catchment overview", "map"), replaces: SeededName, preview: false)));

        answer.GetProperty("written").GetBoolean().Should().BeFalse();
        var refusal = answer.GetProperty("refusals").EnumerateArray().Should().ContainSingle().Subject;
        refusal.GetProperty("code").GetString().Should().Be("replacesAPageTheSeedPublished");
        refusal.GetProperty("sentence").GetString().Should().Be("The page “Catchments” is the seed’s and is not replaced; publish under a new name.");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task Another_name_with_replaces_and_a_new_page_with_no_name_are_refused_in_words_and_write_nothing()
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var anotherName = await server.Client.CallToolAsync("publish_page", Publishing(NewName, Described(NewTitle), replaces: AssistantsName, preview: false));
        var noName = await server.Client.CallToolAsync("publish_page", Publishing(name: null, Described(NewTitle), preview: false));

        anotherName.IsError.Should().BeTrue();
        TextOf(anotherName).Should().Contain("With replaces the page keeps its name; leave name out.");
        noName.IsError.Should().BeTrue();
        TextOf(noName).Should().Contain("A new page needs a name.");
        model.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task An_agreed_publish_of_a_new_page_where_the_model_read_binds_no_kind_to_the_page_role_is_refused_in_words_and_writes_nothing()
    {
        var model = new ModelTakingPages(readBindsThePageRole: false);
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Publishing(NewName, Described(NewTitle));

        var answer = await server.Client.CallToolAsync("publish_page", Agreed(arguments, await DigestOfAsync(server, arguments)));

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("binds no kind to the page role");
        model.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task A_publish_with_no_reason_is_refused_before_anything_is_read(string? reason)
    {
        var model = new ModelTakingPages();
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Publishing(NewName, Described(NewTitle));
        arguments["reason"] = reason;

        var answer = await server.Client.CallToolAsync("publish_page", arguments);

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("needs a reason");
        model.Selections.Should().Be(0);
    }

    [Fact]
    public async Task A_write_Mycelium_refuses_fails_the_publish_and_is_reported_as_not_made()
    {
        var model = new ModelTakingPages(takingWrites: false);
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));
        var arguments = Publishing(NewName, Described(NewTitle));

        var answer = await server.Client.CallToolAsync("publish_page", Agreed(arguments, await DigestOfAsync(server, arguments)));

        answer.IsError.Should().BeTrue();
        TextOf(answer).Should().Contain("nothing was written");
        model.Reports.Should().ContainSingle();
    }

    [Fact]
    public async Task A_report_Mycelium_does_not_take_does_not_fail_the_publish()
    {
        var model = new ModelTakingPages(takingReports: false);
        await using var server = await StartAsync(MyceliumFor(() => "editor", model.Answer));

        var answer = await PublishedAsync(server, Publishing(NewName, Described(NewTitle)));

        answer.GetProperty("written").GetBoolean().Should().BeTrue();
        answer.GetProperty("reported").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Each_call_an_agreed_publish_makes_reaches_a_route_the_tool_states()
    {
        var model = new ModelTakingPages();
        var called = new ConcurrentQueue<(string Method, string Path)>();
        await using var server = await StartAsync(Recorded(MyceliumFor(() => "editor", model.Answer), called));

        await PublishedAsync(server, Publishing(NewName, Described(NewTitle)));

        model.Reports.Should().ContainSingle();
        EveryRouteIsStatedByAToolOrExcludedForAReasonTests.CallsNotStated("publish_page", called).Should().BeEmpty();
    }

    private static string QuotedInAReport(string text) => $"\\u0022{text}\\u0022";

    private static object Described(string title, string icon = "droplet", params object[] widgets) => new
    {
        title,
        icon,
        sections = new object[] { new { title = "Watch", widgets } },
    };

    private static Dictionary<string, object?> Publishing(string? name, object description, string? replaces = null, bool preview = true, string? digest = null)
    {
        var arguments = new Dictionary<string, object?> { ["description"] = description, ["reason"] = Reason, ["preview"] = preview };
        if (name is not null) arguments["name"] = name;
        if (replaces is not null) arguments["replaces"] = replaces;
        if (digest is not null) arguments[Confirmation.DigestParameter] = digest;
        return arguments;
    }

    private static McpClientOptions AChatApplicationWhosePersonAgrees(List<string> shown) => new()
    {
        ProtocolVersion = AProtocolVersionWhoseChatApplicationsAskThePerson,
        Handlers = new McpClientHandlers
        {
            ElicitationHandler = (asked, _) =>
            {
                shown.Add(asked!.Message);
                return ValueTask.FromResult(new ElicitResult { Action = "accept" });
            },
        },
    };

    private static Dictionary<string, object?> Agreed(Dictionary<string, object?> arguments, string digest) =>
        new(arguments) { ["preview"] = false, [Confirmation.DigestParameter] = digest };

    private static async Task<string> DigestOfAsync(ServerUnderTest server, Dictionary<string, object?> arguments) =>
        Parsed(await server.Client.CallToolAsync("publish_page", arguments)).GetProperty("digest").GetString()!;

    private static async Task<JsonElement> PublishedAsync(ServerUnderTest server, Dictionary<string, object?> arguments) =>
        Parsed(await server.Client.CallToolAsync("publish_page", Agreed(arguments, await DigestOfAsync(server, arguments))));

    private static JsonElement Parsed(CallToolResult result)
    {
        result.IsError.Should().NotBe(true, TextOf(result));
        return JsonDocument.Parse(TextOf(result)).RootElement;
    }

    private sealed class ModelTakingPages(bool bindsThePageRole = true, bool takingReports = true, bool takingWrites = true, bool readBindsThePageRole = true)
    {
        private readonly List<(string Id, string Name, string Description)> _pages =
        [
            (SeededPage, SeededName, JsonSerializer.Serialize(Described("Catchment overview", "map"))),
            (AssistantsPage, AssistantsName, WithTheDesignersMark(Described(AssistantsTitle, AssistantsIcon))),
        ];

        public List<(string Route, string Body)> Writes { get; } = [];
        public List<string> Reports { get; } = [];
        public List<string> OtherReads { get; } = [];
        public int Selections { get; private set; }

        public HttpResponseMessage Answer(HttpRequestMessage request)
        {
            if (TheActionKindWhereAsked(request) is { } actionKind) return actionKind;
            if (ServerUnderTest.AsksWhatTheModelMarksAsPersonal(request)) return new HttpResponseMessage(HttpStatusCode.NotFound);
            var path = request.RequestUri!.AbsolutePath;
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";
            if (request.Method == HttpMethod.Get && path == "/api/things" && request.RequestUri.Query.Contains("boundBy=" + PageRoles.Page))
                return bindsThePageRole ? Json($$"""{"Id":"{{PageKind}}","Name":"Page"}""") : new HttpResponseMessage(HttpStatusCode.NotFound);
            if (path == "/api/snapshots")
            {
                Selections++;
                var read = readBindsThePageRole ? HandMadePages.Selection([.. _pages]) : HandMadePages.SelectionBindingNoKindToThePageRole();
                return Json($$"""{"watermark":1,"snapshot":{{read}}}""");
            }
            if (path == "/api/operator-activity")
            {
                Reports.Add(body);
                return takingReports ? new HttpResponseMessage(HttpStatusCode.Accepted) : Json("""{"error":"Not taken"}""", HttpStatusCode.Forbidden);
            }
            if (request.Method == HttpMethod.Get)
            {
                OtherReads.Add(path);
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            Writes.Add(($"{request.Method} {path}", body));
            if (!takingWrites) return Json("""{"error":"This key may not write a page"}""", HttpStatusCode.Forbidden);
            if (path == "/api/model/fragment")
            {
                var thing = JsonNode.Parse(body)!["Things"]![0]!;
                _pages.Add(((string)thing["Id"]!, (string)thing["Name"]!, (string)thing["Properties"]!["specification"]!["value"]!));
                return Json("""{"thingsCreated":1,"thingsUpdated":0,"relationshipsCreated":1,"things":[]}""");
            }
            return Json($$"""{"Id":"{{AssistantsPage}}"}""");
        }

        private static string WithTheDesignersMark(object description)
        {
            var marked = JsonNode.Parse(JsonSerializer.Serialize(description))!.AsObject();
            marked["designed"] = true;
            return marked.ToJsonString();
        }
    }
}
