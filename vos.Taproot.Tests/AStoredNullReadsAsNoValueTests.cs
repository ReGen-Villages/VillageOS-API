using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace vos.Taproot.Tests;

public class AStoredNullReadsAsNoValueTests
{
    private static readonly Guid Spring = Guid.Parse("0d6c1a0e-9f55-4a0e-8a59-0d3e7b0c2f44");

    private static ModelSnapshot AModelHolding(string springsProperties) => new(
        new Dictionary<Guid, JsonElement>(),
        JsonDocument.Parse("[]").RootElement,
        JsonDocument.Parse($$"""{"{{Spring}}":{{springsProperties}}}""").RootElement);

    [Theory]
    [InlineData("""{"flow":{"Value":null}}""")]
    [InlineData("""{"flow":null}""")]
    [InlineData("""{"Spring.flow":{"Value":null}}""")]
    public void A_property_whose_stored_value_is_null_reads_as_no_value(string springsProperties) =>
        ModelReading.Value(AModelHolding(springsProperties), Spring, "flow").Should().BeNull();
}
