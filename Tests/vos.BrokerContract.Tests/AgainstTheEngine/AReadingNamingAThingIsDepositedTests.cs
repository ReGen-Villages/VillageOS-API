using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using Xunit;
using TributaryClient = vos.Service.Tributary.Services.MyceliumClient;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class AReadingNamingAThingIsDepositedTests : IClassFixture<TheEngine>
{
    private const string Group = "designStrategyGroup";
    private static readonly DateTime Hour = new(2025, 7, 1, 14, 0, 0, DateTimeKind.Utc);

    private readonly TheEngine _engine;

    public AReadingNamingAThingIsDepositedTests(TheEngine engine) => _engine = engine;

    private TributaryClient Depositor() => new(
        _engine.ClientFactory, NullLogger<TributaryClient>.Instance, TheEngine.Url, TimeProvider.System,
        launchToken: new LaunchToken(_engine.AdminToken));

    // TypedProperties sends no identifier type, so the site declares its group reading here.
    private async Task<Guid> DeclareSiteAsync(string name)
    {
        var site = Guid.NewGuid();
        var written = await _engine.Admin.PostAsJsonAsync("/api/things", new
        {
            Id = site,
            Name = name,
            Properties = new Dictionary<string, object>
            {
                [Group] = new { typeInfo = "vos.Guid", value = (string?)null, mode = "FullHistory" },
            },
        });
        written.IsSuccessStatusCode.Should().BeTrue(await written.Content.ReadAsStringAsync());
        return site;
    }

    [FactAgainstTheEngine]
    public async Task Bug10206_A_deposited_reading_naming_a_Thing_is_taken_and_read_back_as_the_identifier()
    {
        var site = await DeclareSiteAsync("Alder Field");
        var heatingNeeded = await _engine.DeclareAsync("Heating needed");

        var answer = await Depositor().DepositReadingsAsync(site, [new ObservationSample(Group, heatingNeeded, Hour)]);

        answer.Accepted.Should().BeTrue(answer.Refusal);
        var history = await _engine.Admin.GetFromJsonAsync<JsonElement>($"/api/things/{site}/properties/{Group}/history");
        history.GetProperty("samples").EnumerateArray()
            .Where(sample => sample.GetProperty("observedAt").GetDateTime() == Hour)
            .Select(sample => sample.GetProperty("value").GetGuid())
            .Should().Equal(heatingNeeded);
    }
}
