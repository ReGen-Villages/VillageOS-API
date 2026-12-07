using System.Text.Json;
using FluentAssertions;
using vos.Hypha.Tools;
using Xunit;

namespace vos.Hypha.Tests;

public class ATextIsQuotedTests
{
    [Theory]
    [InlineData("Ålvik south slope")]
    [InlineData("وادي النبع")]
    public void A_name_keeps_every_letter(string name) =>
        QuotedText.Of(name).Should().Be($"\"{name}\"");

    [Theory]
    [InlineData("a \"quoted\" word")]
    [InlineData("one line\nand another")]
    [InlineData("a back\\slash")]
    public void A_text_that_could_end_the_quotation_is_escaped_and_reads_back_as_sent(string text)
    {
        var quoted = QuotedText.Of(text);

        quoted.Should().NotContain("\n");
        quoted[1..^1].Replace("\\\"", "").Replace("\\\\", "").Should().NotContain("\"");
        JsonSerializer.Deserialize<string>(quoted).Should().Be(text);
    }
}
