using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using vos.Service.Phloem.Services;
using Xunit;

namespace vos.Service.Phloem.Tests;

public class SignedPartsTests
{
    public const string ProposedName = "the gauge at the north weir";

    private const string Header = """{"alg":"HS256","typ":"vos-part","kid":"a key"}""";

    public static string APart(int things = 2, int relationships = 1) => Signed(Header, JsonSerializer.Serialize(new
    {
        fragment = new
        {
            Name = ProposedName,
            Things = Enumerable.Repeat(new { Name = ProposedName }, things),
            Relationships = Enumerable.Repeat(new { }, relationships),
        },
    }));

    private static string Signed(string header, string payload) =>
        $"{Encoded(header)}.{Encoded(payload)}.{Encoded("a signature")}";

    private static string Encoded(string text) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));

    private static string WithoutParts(string json) =>
        SignedParts.LeftOutOf(JsonDocument.Parse(json).RootElement).GetRawText();

    [Fact]
    public void A_part_is_replaced_by_how_much_it_proposes_wherever_it_stands()
    {
        var part = APart();

        WithoutParts($$$"""{"level":1.50,"parts":{"gauge":"{{{part}}}","more":[null,"{{{part}}}"]}}""")
            .Should().Be("""{"level":1.50,"parts":{"gauge":{"proposedThings":2,"proposedRelationships":1},"more":[null,{"proposedThings":2,"proposedRelationships":1}]}}""");
    }

    [Fact]
    public void A_part_on_its_own_is_replaced()
    {
        WithoutParts($"\"{APart(things: 0, relationships: 3)}\"").Should().Be("""{"proposedThings":0,"proposedRelationships":3}""");
    }

    [Fact]
    public void A_part_in_a_list_is_replaced()
    {
        WithoutParts($"""["north","{APart()}"]""").Should().Be("""["north",{"proposedThings":2,"proposedRelationships":1}]""");
    }

    [Theory]
    [InlineData("""["north",{"proposedThings":2,"proposedRelationships":1}]""", true)]
    [InlineData("""["north",{"level":2}]""", false)]
    public void A_list_read_back_says_whether_a_part_was_left_out_of_it(string json, bool lacksOne) =>
        SignedParts.LacksOne(JsonDocument.Parse(json).RootElement).Should().Be(lacksOne);

    public static TheoryData<string> WhatIsNoPart() => new()
    {
        """{ "level" : 1.50, "note": "north.weir.gauge" }""",
        "\"" + Signed("""{"alg":"RS256","typ":"JWT"}""", "{}") + "\"",
        "\"" + Signed("[]", "{}") + "\"",
        "\"two.dots.\"",
        "null",
    };

    [Theory]
    [MemberData(nameof(WhatIsNoPart))]
    public void A_value_without_a_part_stays_letter_by_letter(string json) => WithoutParts(json).Should().Be(json);

    [Fact]
    public void A_sentence_that_quotes_parts_keeps_its_words_and_loses_the_parts()
    {
        SignedParts.LeftOutOf($"Its rule answered \"{APart()}\", and parts.{APart()} is no Thing.")
            .Should().Be("Its rule answered \"(a signed part)\", and parts.(a signed part) is no Thing.");
    }

    [Fact]
    public void A_sentence_inside_written_JSON_loses_the_part_it_quotes()
    {
        var written = JsonSerializer.Serialize(new { note = $"It answered \"{APart()}\"." });

        SignedParts.LeftOutOf(written).Should().Be(JsonSerializer.Serialize(new { note = "It answered \"(a signed part)\"." }));
    }

    [Theory]
    [InlineData("The gauge north.weir.level answered nothing.")]
    [InlineData("eyJ.is.no header")]
    [InlineData("")]
    [InlineData(null)]
    public void A_sentence_without_a_part_stays_letter_by_letter(string? sentence) =>
        SignedParts.LeftOutOf(sentence).Should().Be(sentence);

    [Fact]
    public void A_sentence_that_quotes_another_signed_text_keeps_it()
    {
        var sentence = $"The service answered {Signed("""{"alg":"RS256","typ":"JWT"}""", "{}")}.";

        SignedParts.LeftOutOf(sentence).Should().Be(sentence);
    }

    [Theory]
    [InlineData("no JSON")]
    [InlineData("""{"fragment":{"Things":7}}""")]
    [InlineData("{}")]
    public void A_part_whose_content_cannot_be_counted_is_left_out_all_the_same(string payload)
    {
        WithoutParts("\"" + Signed(Header, payload) + "\"").Should().Be("""{"proposedThings":0,"proposedRelationships":0}""");
    }
}
