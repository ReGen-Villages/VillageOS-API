using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;
using vos.Service.Stomata.Services;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class StomataRelatesAMonthToItsSectorTests : IClassFixture<TheEngine>
{
    private static readonly string[] MonthNames =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    private readonly TheEngine _engine;

    public StomataRelatesAMonthToItsSectorTests(TheEngine engine) => _engine = engine;

    private async Task<DateTimeOffset> ModelNowAsync() =>
        (await _engine.Admin.GetFromJsonAsync<ModelTimeReading>("/api/time", JsonSerializerOptions.Web))!.Now;

    private async Task<Guid> MemberAsync(Guid kind, string name, string property, object value)
    {
        var member = await _engine.DeclareAsync(name, properties: new Dictionary<string, object?> { [property] = value });
        await _engine.RelateAsync(member, await _engine.TheOnlyThingNamedAsync(PlatformPredicates.Is), kind);
        return member;
    }

    private async Task WriteAsync(Guid study, Guid sector)
    {
        var read = await new SubscriptionClient(
                _engine.ClientFactory, NullLogger<SubscriptionClient>.Instance, TheEngine.Url, new LaunchToken(_engine.AdminToken))
            .ReadSnapshotAsync(StomataNode.Selector(study));
        var months = MonthlyPrevailingWinds.From(read.Snapshot, study, out var lacking);
        months.Should().NotBeNull(lacking);
        var written = await _engine.Admin.PostAsync("/api/model/fragment", new StringContent(
            JsonSerializer.Serialize(months!.Write("a study", new Dictionary<int, Guid> { [1] = sector })), Encoding.UTF8, "application/json"));
        written.IsSuccessStatusCode.Should().BeTrue("the engine takes the months' write, but it answered {0}: {1}",
            (int)written.StatusCode, await written.Content.ReadAsStringAsync());
    }

    private async Task<bool> HoldsAsync(DateTimeOffset instant, bool retracted, Guid row, Guid predicate, Guid sector)
    {
        var model = await _engine.Admin.GetFromJsonAsync<JsonElement>(
            $"/api/model?timestamp={Uri.EscapeDataString(instant.ToString("O"))}{(retracted ? "&retracted=true" : "")}");
        return model.GetProperty("Relationships").EnumerateArray().Any(edge =>
            edge.GetProperty("SubjectId").GetGuid() == row && edge.GetProperty("PredicateId").GetGuid() == predicate
            && edge.GetProperty("TargetId").GetGuid() == sector);
    }

    [FactAgainstTheEngine]
    public async Task A_read_between_two_runs_holds_the_first_runs_sector_only_when_it_asks_for_retracted_items()
    {
        await _engine.DeclareOnceAsync(PlatformPredicates.Is);
        await _engine.PlayingAsync(LandIntakeRoles.Holding, "keeps");
        var monthKind = await _engine.PlayingAsync(StomataRoles.MonthOfTheYear, "MonthOfTheYear", isArchetype: true);
        var months = new List<Guid>();
        foreach (var (name, order) in MonthNames.Select((name, at) => (name, at + 1L)))
            months.Add(await MemberAsync(monthKind, name, MonthlyPrevailingWinds.OrderProperty, order));
        var january = months[0];
        var sectorKind = await _engine.PlayingAsync(StomataRoles.WindDirectionSector, "WindDirectionSector", isArchetype: true);
        var east = await MemberAsync(sectorKind, "East", WindRose.CentreDegreesProperty, 90.0);
        var south = await MemberAsync(sectorKind, "South", WindRose.CentreDegreesProperty, 180.0);
        await _engine.PlayingAsync(StomataRoles.MonthlyPrevailingWind, "MonthlyPrevailingWind", isArchetype: true);
        await _engine.PlayingAsync(StomataRoles.ForMonth, "forMonth");
        var prevailsFrom = await _engine.PlayingAsync(StomataRoles.PrevailsFrom, "prevailsFrom");
        var study = await _engine.DeclareAsync("a study");
        var row = MonthlyPrevailingWinds.RowOf(study, january);

        await WriteAsync(study, east);
        var between = await ModelNowAsync();
        await Settle.UntilAsync(async () => await ModelNowAsync() > between, "the model's clock moves on past the instant read between the runs");
        await WriteAsync(study, south);
        var now = await ModelNowAsync();

        (await HoldsAsync(between, retracted: true, row, prevailsFrom, east)).Should().BeTrue();
        (await HoldsAsync(between, retracted: false, row, prevailsFrom, east)).Should().BeFalse();
        (await HoldsAsync(now, retracted: false, row, prevailsFrom, south)).Should().BeTrue();
        (await HoldsAsync(now, retracted: false, row, prevailsFrom, east)).Should().BeFalse();
    }
}
