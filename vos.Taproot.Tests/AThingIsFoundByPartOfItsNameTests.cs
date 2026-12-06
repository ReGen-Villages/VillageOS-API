using System.Net;
using System.Text;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Taproot.Tests;

[Collection(nameof(CliEnvVarCollection))]
public class AThingIsFoundByPartOfItsNameTests
{
    private const string MyceliumUrl = "https://localhost:7243";

    private const string TwoSprings = """[{"Id":"0d6c1a0e-9f55-4a0e-8a59-0d3e7b0c2f44","Name":"North spring"},{"Id":"5b8e2d1c-7a44-4f0b-9c3d-1e2f3a4b5c66","Name":"South spring"}]""";

    private static HttpResponseMessage Json(string body, int? totalCount = null)
    {
        var answer = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (totalCount is { } count) answer.Headers.Add("X-Total-Count", count.ToString());
        return answer;
    }

    private static (MyceliumClient Client, MockHttpMessageHandler Mycelium) AModelAnswering(
        Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var mycelium = new MockHttpMessageHandler(request =>
            request.RequestUri!.AbsolutePath == "/api/auth/token" ? Json("""{"token":"a-token"}""") : answer(request));
        return (new MyceliumClient(MyceliumUrl, "an-api-key", mycelium), mycelium);
    }

    private static List<HttpRequestMessage> AskedOf(MockHttpMessageHandler mycelium) =>
        mycelium.Requests.Where(request => request.RequestUri!.AbsolutePath != "/api/auth/token").ToList();

    [Fact]
    public async Task A_list_read_carries_the_part_of_a_name_and_answers_the_count_the_platform_gives()
    {
        var (client, mycelium) = AModelAnswering(_ => Json(TwoSprings, totalCount: 7));

        var listed = await client.GetThingsWithCountAsync(new ThingListNarrowing(Limit: 2, NameContains: "spring"));

        AskedOf(mycelium).Single().RequestUri!.Query.Should().Contain("limit=2").And.Contain("nameContains=spring");
        listed.Things.GetArrayLength().Should().Be(2);
        listed.Matched.Should().Be(7);
    }

    [Fact]
    public async Task A_list_read_without_the_count_header_has_no_count()
    {
        var (client, _) = AModelAnswering(_ => Json(TwoSprings));

        var listed = await client.GetThingsWithCountAsync(new ThingListNarrowing(NameContains: "spring"));

        listed.Matched.Should().BeNull();
    }

    [Theory]
    [InlineData("", "nameContains=")]
    [InlineData(" ", "nameContains=%20")]
    public async Task An_empty_or_blank_part_of_a_name_is_sent_for_the_platform_to_answer(string part, string sent)
    {
        var (client, mycelium) = AModelAnswering(_ => Json("[]"));

        await client.GetThingsAsync(new ThingListNarrowing(NameContains: part));

        AskedOf(mycelium).Single().RequestUri!.Query.Should().Contain(sent);
    }

    [Fact]
    public async Task A_search_asks_once_with_the_text_the_narrowing_and_the_most_and_never_reads_the_bare_list()
    {
        var (client, mycelium) = AModelAnswering(_ => Json(TwoSprings, totalCount: 2));

        await ThingSearch.ByPartOfANameAsync(client, "spring", new ThingListNarrowing(Type: "Spring"), atMost: 3);

        var asked = AskedOf(mycelium);
        asked.Should().ContainSingle();
        asked[0].RequestUri!.AbsolutePath.Should().Be("/api/things");
        asked[0].RequestUri!.Query.Should().Contain("type=Spring").And.Contain("limit=3").And.Contain("nameContains=spring");
    }

    [Fact]
    public async Task With_a_most_below_the_matches_that_many_are_answered_and_more_are_said_to_exist()
    {
        var (client, _) = AModelAnswering(_ => Json(TwoSprings, totalCount: 10));

        var found = await ThingSearch.ByPartOfANameAsync(client, "spring", atMost: 2);

        found!.Things.Select(thing => thing.Name).Should().Equal("North spring", "South spring");
        found.Matched.Should().Be(10);
        found.MoreExist.Should().BeTrue();
    }

    [Fact]
    public async Task Asked_for_every_match_the_count_is_the_length_of_the_answer()
    {
        var (client, mycelium) = AModelAnswering(_ => Json(TwoSprings));

        var found = await ThingSearch.ByPartOfANameAsync(client, "spring");

        AskedOf(mycelium).Single().RequestUri!.Query.Should().NotContain("limit=");
        found!.Matched.Should().Be(2);
        found.MoreExist.Should().BeFalse();
    }

    [Fact]
    public async Task A_capped_answer_without_the_count_is_refused()
    {
        var (client, _) = AModelAnswering(_ => Json(TwoSprings));

        var found = await ThingSearch.ByPartOfANameAsync(client, "spring", atMost: 2);

        found.Should().BeNull();
    }

    [Fact]
    public async Task The_properties_asked_for_are_answered_with_each_Thing_found()
    {
        var (client, _) = AModelAnswering(_ =>
            Json("""[{"Id":"0d6c1a0e-9f55-4a0e-8a59-0d3e7b0c2f44","Name":"North spring","Properties":{"flow":{"Value":3}}}]""", totalCount: 1));

        var found = await ThingSearch.ByPartOfANameAsync(client, "spring", new ThingListNarrowing(Properties: "flow"), atMost: 5);

        found!.Things.Single().Properties!.Value.GetProperty("flow").GetProperty("Value").GetInt32().Should().Be(3);
    }
}
