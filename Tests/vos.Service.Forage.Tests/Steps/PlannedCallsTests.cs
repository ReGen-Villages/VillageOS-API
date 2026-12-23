using System.Text.Json;
using FluentAssertions;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Services;
using vos.Service.Forage.Steps;
using Xunit;

namespace vos.Service.Forage.Tests.Steps;

public class PlannedCallsTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid Source = Guid.NewGuid();
    private static readonly Guid Record = Guid.NewGuid();

    private static OutstandingCall Outstanding(IReadOnlyDictionary<string, string> values) => new(
        new CoveringSource(Source, "OpenMeteo", "OpenMeteoEndpoint", []),
        new SourceCall(Site, "WillowBend", values),
        Record, Attempts: 2);

    private static Dictionary<string, string> Window(string from, string to) => new()
    {
        [CoveringSourceResolver.WindowStartPlaceholder] = from,
        [CoveringSourceResolver.WindowEndPlaceholder] = to,
        ["lat"] = "39.4",
    };

    [Fact]
    public void A_call_with_no_long_history_is_one_item_carrying_its_record()
    {
        var planned = PlannedCalls.From([Outstanding(new Dictionary<string, string> { ["lat"] = "39.4" })], yearsPerSlice: 1)
            .Should().ContainSingle().Subject;

        planned.Should().Be(new PlannedCall("OpenMeteoEndpoint", Site, planned.AddressParameters, Source, "OpenMeteo", "WillowBend", Record, 2));
        planned.AddressParameters["lat"].Should().Be("39.4");
    }

    [Fact]
    public void A_long_history_is_one_item_per_slice_each_asking_for_its_own_dates()
    {
        var planned = PlannedCalls.From([Outstanding(Window("2020-01-01", "2022-12-31"))], yearsPerSlice: 1);

        planned.Select(call => (call.AddressParameters[CoveringSourceResolver.WindowStartPlaceholder], call.AddressParameters[CoveringSourceResolver.WindowEndPlaceholder]))
            .Should().Equal(("2020-01-01", "2020-12-31"), ("2021-01-01", "2021-12-31"), ("2022-01-01", "2022-12-31"));
        planned.Select(call => call.Slice).Should().Equal(new CallSlice(0, 3), new CallSlice(1, 3), new CallSlice(2, 3));
        planned.Should().AllSatisfy(call => call.AddressParameters["lat"].Should().Be("39.4"));
    }

    [Fact]
    public void A_window_that_begins_or_ends_within_a_year_is_still_cut_where_the_calendar_year_ends()
    {
        var planned = PlannedCalls.From([Outstanding(Window("2020-06-15", "2022-03-31"))], yearsPerSlice: 1);

        planned.Select(call => (call.AddressParameters[CoveringSourceResolver.WindowStartPlaceholder], call.AddressParameters[CoveringSourceResolver.WindowEndPlaceholder]))
            .Should().Equal(("2020-06-15", "2020-12-31"), ("2021-01-01", "2021-12-31"), ("2022-01-01", "2022-03-31"));
    }

    private static Dictionary<string, string> WindowStating(string yearsPerSlice) =>
        new(Window("1991-01-01", "2025-12-31")) { [PlannedCalls.YearsPerSliceProperty] = yearsPerSlice };

    [Fact]
    public void A_source_stating_a_slice_as_long_as_its_window_is_one_call()
    {
        var planned = PlannedCalls.From([Outstanding(WindowStating("35"))], yearsPerSlice: 1);

        var call = planned.Should().ContainSingle().Subject;
        call.Slice.Should().BeNull();
        call.AddressParameters[CoveringSourceResolver.WindowStartPlaceholder].Should().Be("1991-01-01");
        call.AddressParameters[CoveringSourceResolver.WindowEndPlaceholder].Should().Be("2025-12-31");
    }

    [Fact]
    public void A_source_stating_its_slice_length_is_cut_into_slices_of_that_many_years()
    {
        var planned = PlannedCalls.From([Outstanding(WindowStating("15"))], yearsPerSlice: 1);

        planned.Select(call => call.AddressParameters[CoveringSourceResolver.WindowStartPlaceholder])
            .Should().Equal("1991-01-01", "2006-01-01", "2021-01-01");
    }

    [Fact]
    public void A_source_stating_no_slice_length_takes_the_services_own()
    {
        var planned = PlannedCalls.From([Outstanding(Window("1991-01-01", "2025-12-31"))], yearsPerSlice: 1);

        planned.Should().HaveCount(35);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-30")]
    [InlineData("1.5")]
    [InlineData("a year")]
    [InlineData("10000")]
    [InlineData("")]
    public void A_slice_length_that_is_not_a_whole_number_of_years_refuses_the_plan_naming_the_source(string stated)
    {
        var plan = () => PlannedCalls.From([Outstanding(WindowStating(stated))], yearsPerSlice: 1);

        plan.Should().Throw<InvalidOperationException>()
            .Which.Message.Should().Contain("'OpenMeteo'").And.Contain(PlannedCalls.YearsPerSliceProperty);
    }

    private static ItemOutcome Slice(PlannedCall call, string? reason, string? word = null) =>
        new(call, word is null ? null : new Dictionary<string, string> { ["level" + call.Slice!.Index] = word }, reason);

    [Fact]
    public void A_call_resolves_only_when_every_slice_did_with_what_each_wrote_together()
    {
        var slices = PlannedCalls.From([Outstanding(Window("2020-01-01", "2022-12-31"))], yearsPerSlice: 1);

        var (call, result) = PlannedCalls.Fold(slices.Select((slice, index) => Slice(slice, null, $"word{index}"))).Should().ContainSingle().Subject;

        result.Resolved.Should().BeTrue();
        result.Written.Should().BeEquivalentTo(new Dictionary<string, string> { ["level0"] = "word0", ["level1"] = "word1", ["level2"] = "word2" });
        call.RecordId.Should().Be(Record);
    }

    [Fact]
    public void A_call_with_a_failed_slice_keeps_that_slices_reason_and_dates()
    {
        var slices = PlannedCalls.From([Outstanding(Window("2020-01-01", "2022-12-31"))], yearsPerSlice: 1);

        var (_, result) = PlannedCalls.Fold([Slice(slices[0], null, "low"), Slice(slices[1], "503: down"), Slice(slices[2], null, "high")])
            .Should().ContainSingle().Subject;

        result.Resolved.Should().BeFalse();
        result.Reason.Should().Be("2021-01-01 to 2021-12-31: 503: down");
        result.Written.Should().BeNull();
    }

    [Fact]
    public void A_call_missing_a_slice_is_unresolved_saying_how_many_came_back()
    {
        var slices = PlannedCalls.From([Outstanding(Window("2020-01-01", "2022-12-31"))], yearsPerSlice: 1);

        var (_, result) = PlannedCalls.Fold([Slice(slices[0], null, "low")]).Should().ContainSingle().Subject;

        result.Reason.Should().Be("2 of 3 slices came back with no answer.");
    }

    [Fact]
    public void A_call_copied_in_part_was_answered_when_the_oldest_of_its_copied_slices_was()
    {
        var slices = PlannedCalls.From([Outstanding(Window("2020-01-01", "2022-12-31"))], yearsPerSlice: 1);
        var (march, may) = (new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc));

        var (_, result) = PlannedCalls.Fold(
            [Slice(slices[0], null) with { AnsweredAt = may }, Slice(slices[1], null) with { AnsweredAt = march }, Slice(slices[2], null)])
            .Should().ContainSingle().Subject;

        result.AnsweredAt.Should().Be(march);
    }

    [Fact]
    public void An_outcome_keeps_the_instant_a_copied_answer_states_and_a_fetched_one_states_none()
    {
        var call = PlannedCalls.From([Outstanding(new Dictionary<string, string>())], yearsPerSlice: 1).Single();
        var copied = JsonSerializer.SerializeToElement(new { call, answeredAt = "2026-03-01T09:00:00Z" }, JsonSerializerOptions.Web);
        var fetched = JsonSerializer.SerializeToElement(new { call }, JsonSerializerOptions.Web);

        PlannedCalls.OutcomeOf(copied, resolved: true).AnsweredAt.Should().Be(new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc));
        PlannedCalls.OutcomeOf(fetched, resolved: true).AnsweredAt.Should().BeNull();
    }

    [Fact]
    public void Calls_about_different_subjects_or_sources_fold_apart()
    {
        var first = PlannedCalls.From([Outstanding(new Dictionary<string, string>())], yearsPerSlice: 1).Single();
        var second = first with { SourceId = Guid.NewGuid() };

        PlannedCalls.Fold([new ItemOutcome(first, null, null), new ItemOutcome(second, null, "400: no")])
            .Select(folded => folded.Result.Resolved).Should().BeEquivalentTo([true, false]);
    }

    [Fact]
    public void An_outcome_keeps_only_text_of_what_was_written()
    {
        var call = PlannedCalls.From([Outstanding(new Dictionary<string, string>())], yearsPerSlice: 1).Single();
        var outcome = JsonSerializer.SerializeToElement(new { call, written = new { level = "low", depth = 3.2 } }, JsonSerializerOptions.Web);

        PlannedCalls.OutcomeOf(outcome, resolved: true).Written.Should().BeEquivalentTo(new Dictionary<string, string> { ["level"] = "low" });
    }

    [Fact]
    public void A_failed_outcome_giving_no_reason_says_so()
    {
        var call = PlannedCalls.From([Outstanding(new Dictionary<string, string>())], yearsPerSlice: 1).Single();
        var outcome = JsonSerializer.SerializeToElement(new { call }, JsonSerializerOptions.Web);

        PlannedCalls.OutcomeOf(outcome, resolved: false).Reason.Should().Be("The call failed and its answer gave no reason.");
    }
}
