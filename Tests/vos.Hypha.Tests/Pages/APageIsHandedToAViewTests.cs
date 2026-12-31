using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using vos.Hypha.Tools.Pages;
using Xunit;
using static vos.Hypha.Tests.ServerUnderTest;

namespace vos.Hypha.Tests.Pages;

public class APageIsHandedToAViewTests
{
    private const string MostBytesHandedToAView = "mostBytesHandedToAView";
    private const string ViewKind = "text/html;profile=mcp-app";
    private const string Settings = "00000000-0000-4000-8000-000000000401";
    private const string LengthenedRead = "/api/temporal/reduce";

    internal static McpClientOptions DrawingViews() => new()
    {
        Capabilities = new ClientCapabilities
        {
            Extensions = new Dictionary<string, object>
            {
                ["io.modelcontextprotocol/ui"] = JsonSerializer.SerializeToElement(new { mimeTypes = new[] { ViewKind } }),
            },
        },
    };

    private static readonly JsonElement s_page = MyceliumAnsweringFromTheRecording.FirstPage;

    internal static Dictionary<string, object?> TheFirstPageForItsFirstThing => new()
    {
        ["page"] = s_page.GetProperty("pageId").GetString(),
        ["scopes"] = new[] { s_page.GetProperty("scopes")[0].GetProperty("id").GetString() },
        ["language"] = "en",
    };

    private static HttpResponseMessage? TheMostBytesWhereAsked(HttpRequestMessage request, int mostBytes)
    {
        if (request.RequestUri!.PathAndQuery == $"/api/things?boundBy={AssistantSettings.Role}")
            return Json($$"""{"Id":"{{Settings}}","Name":"Assistant performance settings"}""");
        return request.RequestUri.AbsolutePath == $"/api/things/{Settings}/properties/by-path/{MostBytesHandedToAView}"
            ? Json($$"""{"Path":"{{MostBytesHandedToAView}}","Value":{{mostBytes}},"Type":"vos.Integer","IsInherited":true}""")
            : null;
    }

    private static HttpResponseMessage FromTheRecording(HttpRequestMessage request, int lengthenedBy)
    {
        var answered = MyceliumAnsweringFromTheRecording.Answer(request);
        if (lengthenedBy == 0 || request.RequestUri!.PathAndQuery != LengthenedRead) return answered;
        var body = answered.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        return Json($$"""{"Lengthened":"{{new string('x', lengthenedBy)}}",{{body[1..]}}""");
    }

    private static Task<ServerUnderTest> ServerFor(McpClientOptions? chatApplication, int? mostBytes = null, int lengthenedBy = 0) =>
        StartAsync(
            MyceliumFor(() => "viewer", request =>
                (mostBytes is { } most ? TheMostBytesWhereAsked(request, most) : null) ?? FromTheRecording(request, lengthenedBy)),
            chatApplication);

    private static async Task<CallToolResult> ReadAsync(ServerUnderTest server)
    {
        var answer = await server.Client.CallToolAsync("read_page", TheFirstPageForItsFirstThing);
        answer.IsError.Should().NotBe(true, TextOf(answer));
        return answer;
    }

    private static JsonElement HandedIn(CallToolResult answer)
    {
        answer.StructuredContent.Should().NotBeNull("the application said that it draws views");
        return JsonSerializer.SerializeToElement(answer.StructuredContent);
    }

    private static JsonElement Parsed(CallToolResult answer) => JsonDocument.Parse(TextOf(answer)).RootElement;

    // Cut out of what went over the wire, because the limit counts the bytes sent and a parsed answer has lost how they were written.
    private static int BytesHandedAsSent(ServerUnderTest server)
    {
        var lastMessage = server.SentToTheChatApplication.TrimEnd('\n').Split('\n')[^1];
        using var sent = JsonDocument.Parse(lastMessage);
        return Encoding.UTF8.GetByteCount(sent.RootElement.GetProperty("result").GetProperty("structuredContent").GetRawText());
    }

    [Fact]
    public async Task A_page_is_handed_to_a_view_only_by_a_build_that_holds_the_view()
    {
        await using var server = await ServerFor(DrawingViews());

        var readPage = (await server.Client.ListToolsAsync()).Single(listed => listed.Name == "read_page");
        var answer = await ReadAsync(server);

        (readPage.ProtocolTool.Meta?["ui"] is not null).Should().Be(PageView.IsBuilt);
        (answer.StructuredContent is not null).Should().Be(PageView.IsBuilt);
        Parsed(answer).EnumerateObject().Select(field => field.Name).Should().Equal("readings");
    }

    [FactWhereTheViewIsBuilt]
    public async Task An_application_that_draws_views_is_handed_the_answers_the_page_was_read_from_beside_the_same_words()
    {
        await using var words = await ServerFor(chatApplication: null);
        await using var views = await ServerFor(DrawingViews());

        var worded = await ReadAsync(words);
        var drawn = await ReadAsync(views);

        TextOf(drawn).Should().Be(TextOf(worded));
        var handed = HandedIn(drawn);
        handed.GetProperty("pageId").GetString().Should().Be(s_page.GetProperty("pageId").GetString());
        handed.GetProperty("scopeIds").EnumerateArray().Select(scope => scope.GetString())
            .Should().Equal(s_page.GetProperty("scopes")[0].GetProperty("id").GetString());
        handed.GetProperty("language").GetString().Should().Be("en");
        handed.GetProperty("things").EnumerateArray().Select(thing => thing.GetProperty("Id").GetString())
            .Should().OnlyHaveUniqueItems().And.Contain(s_page.GetProperty("pageId").GetString());
        handed.GetProperty("relationships").EnumerateArray().Select(relationship => relationship.GetProperty("Id").GetString())
            .Should().NotBeEmpty().And.OnlyHaveUniqueItems();
        handed.GetProperty("refused").EnumerateArray().Select(read => read.GetProperty("path").GetString())
            .Should().Equal("/api/endpoints/echo");
    }

    [FactWhereTheViewIsBuilt]
    public async Task Every_question_the_page_asked_is_handed_over_with_the_answer_the_platform_gave()
    {
        var asked = new ConcurrentDictionary<string, string>();
        await using var server = await StartAsync(MyceliumFor(() => "viewer", request =>
        {
            var answered = MyceliumAnsweringFromTheRecording.Answer(request);
            var path = request.RequestUri!.PathAndQuery;
            if (answered.IsSuccessStatusCode && (path.StartsWith("/api/states/") || path.StartsWith("/api/temporal/") || path.EndsWith("/ranges")))
                asked[$"{request.Method} {path} {request.Content?.ReadAsStringAsync().GetAwaiter().GetResult()}"] =
                    answered.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return answered;
        }), DrawingViews());

        var handed = HandedIn(await ReadAsync(server)).GetProperty("answers").EnumerateArray().ToDictionary(
            each => $"{each.GetProperty("method").GetString()} {each.GetProperty("path").GetString()} {each.GetProperty("body").GetString()}",
            each => each.GetProperty("answer").GetString()!);

        asked.Should().NotBeEmpty();
        handed.Keys.Should().BeEquivalentTo(asked.Keys);
        handed.Where(IsHandedWhole).Should().BeEquivalentTo(asked.Where(IsHandedWhole));

        static bool IsHandedWhole(KeyValuePair<string, string> answered) => !answered.Key.Contains("/ranges ");
    }

    [FactWhereTheViewIsBuilt]
    public async Task What_is_handed_over_is_not_repeated_as_text()
    {
        await using var server = await ServerFor(DrawingViews());

        var answer = await ReadAsync(server);

        HandedIn(answer);
        answer.Content.Should().ContainSingle().Which.Should().BeOfType<TextContentBlock>()
            .Which.Text.Should().NotContain("\"relationships\"").And.NotContain("PredicateId");
    }

    [Fact]
    public async Task An_application_that_does_not_say_it_draws_views_gets_the_words_alone()
    {
        await using var server = await ServerFor(chatApplication: null);

        var answer = await ReadAsync(server);

        answer.StructuredContent.Should().BeNull();
        (answer.Meta?["ui"]).Should().BeNull();
        answer.Content.Should().ContainSingle();
        Parsed(answer).EnumerateObject().Select(field => field.Name).Should().Equal("readings");
    }

    [TheoryWhereTheViewIsBuilt]
    [InlineData(null, 1_048_576)]
    [InlineData(0, 1_048_576)]
    [InlineData(400_000, 400_000)]
    public async Task A_page_is_handed_over_up_to_the_bytes_the_model_states_and_up_to_one_mebibyte_where_it_states_none(int? stated, int most)
    {
        await using var measured = await ServerFor(DrawingViews(), stated, lengthenedBy: 1);
        HandedIn(await ReadAsync(measured));
        var toTheLimit = most - BytesHandedAsSent(measured) + 1;
        await using var atTheLimit = await ServerFor(DrawingViews(), stated, toTheLimit);
        await using var aboveIt = await ServerFor(DrawingViews(), stated, toTheLimit + 1);

        HandedIn(await ReadAsync(atTheLimit));
        var tooLarge = await ReadAsync(aboveIt);

        BytesHandedAsSent(atTheLimit).Should().Be(most);
        tooLarge.StructuredContent.Should().BeNull();
        var words = Parsed(tooLarge);
        words.GetProperty("notDrawn").GetString().Should().Contain("too large to draw");
        words.GetProperty("readings").GetArrayLength().Should().Be(1, "the page is still answered in words");
    }

    [FactWhereTheViewIsBuilt]
    public async Task A_page_read_a_second_time_is_asked_of_the_platform_again()
    {
        var asked = new ConcurrentQueue<(string Method, string Path)>();
        await using var server = await StartAsync(
            MyceliumFor(() => "viewer", Recorded(MyceliumAnsweringFromTheRecording.Answer, asked)), DrawingViews());

        HandedIn(await ReadAsync(server));
        var first = asked.Count(each => each.Path.StartsWith("/api/states/"));
        HandedIn(await ReadAsync(server));

        first.Should().BePositive();
        asked.Count(each => each.Path.StartsWith("/api/states/")).Should().Be(2 * first);
    }

    [FactWhereTheViewIsBuilt]
    public async Task The_page_tool_names_a_view_that_the_server_serves_as_one_page_declaring_no_outside_address()
    {
        await using var server = await ServerFor(DrawingViews());

        var tool = (await server.Client.ListToolsAsync()).Single(listed => listed.Name == "read_page");
        var address = tool.ProtocolTool.Meta!["ui"]!["resourceUri"]!.GetValue<string>();
        var view = (await server.Client.ListResourcesAsync()).Should().ContainSingle(resource => resource.Uri == address).Subject;
        var served = (await server.Client.ReadResourceAsync(address)).Contents
            .Should().ContainSingle().Which.Should().BeOfType<TextResourceContents>().Subject;

        address.Should().StartWith("ui://");
        view.MimeType.Should().Be(ViewKind);
        served.MimeType.Should().Be(ViewKind);
        served.Text.Should().StartWithEquivalentOf("<!doctype html>");
        (served.Meta?["ui"]?["csp"]).Should().BeNull("an application lets a view reach only the addresses it declares");
    }
}
