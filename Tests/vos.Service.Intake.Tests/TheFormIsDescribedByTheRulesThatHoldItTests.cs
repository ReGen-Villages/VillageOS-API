using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using Xunit;

namespace vos.Service.Intake.Tests;

public class TheFormIsDescribedByTheRulesThatHoldItTests
{
    private const string Route = "/submissions/form-description";
    private const string Entry = "[]";

    private static readonly JsonSerializerOptions AsAFormIsPosted = new(JsonSerializerDefaults.Web);

    private sealed record Described(
        string Field, string Type, bool Required, int? MostCharacters, double? Least, double? Most, int? FewestEntries, int? MostEntries);

    private sealed record Description(IReadOnlyList<Described> Fields);

    private static async Task<IReadOnlyList<Described>> DescribedAsync()
    {
        await using var service = new IntakeWebApplicationFactory();
        var answer = await service.CreateClient().GetAsync(Route);
        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await answer.Content.ReadFromJsonAsync<Description>())!.Fields;
    }

    [Fact]
    public async Task Every_field_a_submission_may_carry_is_described_once()
    {
        var described = await DescribedAsync();

        described.Select(field => field.Field).Should().BeEquivalentTo(FieldsOf(typeof(Submission), ""));
    }

    [Fact]
    public async Task A_text_one_character_past_its_described_limit_is_refused_and_one_at_the_limit_is_read()
    {
        var limited = (await DescribedAsync()).Where(field => field.MostCharacters is not null && field.Type == "text").ToList();

        limited.Should().NotBeEmpty();
        foreach (var field in limited)
        {
            Reading(field.Field, new string('a', field.MostCharacters!.Value)).Should().NotThrow(field.Field);
            Reading(field.Field, new string('a', field.MostCharacters.Value + 1))
                .Should().Throw<SubmissionError>(field.Field).Which.AsRefusal().Code.Should().Be(RefusalCode.FieldTooLong);
        }
    }

    [Fact]
    public async Task A_number_outside_its_described_range_is_refused_and_one_at_either_end_is_read()
    {
        var limited = (await DescribedAsync()).Where(field => field.Least is not null && field.Most is not null).ToList();

        limited.Should().NotBeEmpty();
        foreach (var field in limited)
        {
            Reading(field.Field, NumberFor(field, field.Least!.Value)).Should().NotThrow(field.Field);
            Reading(field.Field, NumberFor(field, field.Most!.Value)).Should().NotThrow(field.Field);
            foreach (var outside in new[] { field.Least.Value - 1, field.Most.Value + 1 })
                Reading(field.Field, NumberFor(field, outside))
                    .Should().Throw<SubmissionError>(field.Field).Which.AsRefusal().Code.Should().Be(RefusalCode.FieldOutOfRange);
        }
    }

    [Fact]
    public async Task A_list_with_one_entry_more_than_described_is_refused_and_a_full_one_is_read()
    {
        var limited = (await DescribedAsync()).Where(field => field.MostEntries is not null).ToList();

        limited.Should().NotBeEmpty();
        foreach (var field in limited)
        {
            Reading(field.Field, ListOf(field.Field, field.MostEntries!.Value)).Should().NotThrow(field.Field);
            Reading(field.Field, ListOf(field.Field, field.MostEntries.Value + 1))
                .Should().Throw<SubmissionError>(field.Field).Which.AsRefusal().Code.Should().Be(RefusalCode.FieldTooMany);
        }
    }

    [Fact]
    public async Task A_boundary_with_one_corner_fewer_than_described_is_refused()
    {
        var boundary = (await DescribedAsync()).Single(field => field.Field == "parcel.boundary");
        var submission = WholeSubmission();

        submission["parcel"]!["boundary"] = ListOf("parcel.boundary", boundary.FewestEntries!.Value - 1);

        Composing(submission).Should().Throw<SubmissionError>().Which.AsRefusal().Code.Should().Be(RefusalCode.BoundaryTooFewCorners);
    }

    [Fact]
    public async Task A_submission_without_a_field_is_refused_exactly_where_the_field_is_described_as_required()
    {
        var described = await DescribedAsync();
        Composing(WholeSubmission()).Should().NotThrow();

        var refusedWithout = described.Select(field => field.Field).Where(field =>
        {
            var submission = WholeSubmission();
            return Remove(submission, field) && IsRefused(submission);
        });

        refusedWithout.Should().BeEquivalentTo(described.Where(field => field.Required).Select(field => field.Field));
    }

    [Fact]
    public async Task The_form_is_described_with_no_read_of_the_model()
    {
        const string followsTheModelClockInTheBackground = "/api/events/stream";
        var asked = 0;
        await using var service = new IntakeWebApplicationFactory
        {
            HandlerCallback = request =>
            {
                if (request.RequestUri!.AbsolutePath != followsTheModelClockInTheBackground) Interlocked.Increment(ref asked);
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            },
        };
        var client = service.CreateClient();
        var askedBefore = Volatile.Read(ref asked);

        (await client.GetAsync(Route)).StatusCode.Should().Be(HttpStatusCode.OK);

        Volatile.Read(ref asked).Should().Be(askedBefore);
    }

    private static IEnumerable<string> FieldsOf(Type submitted, string within)
    {
        foreach (var property in submitted.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var field = within + JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            yield return field;

            var entry = property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)
                ? property.PropertyType.GetGenericArguments()[0]
                : null;
            var held = entry ?? property.PropertyType;
            if (held.Namespace != typeof(Submission).Namespace) continue;
            foreach (var nested in FieldsOf(held, $"{field}{(entry is null ? "" : Entry)}."))
                yield return nested;
        }
    }

    private static Func<Submission> Reading(string field, JsonNode? value) =>
        () => SubmissionReader.Read(Holding(field.Split('.'), value).ToJsonString());

    private static JsonObject Holding(string[] path, JsonNode? value)
    {
        var name = path[0].Replace(Entry, "");
        var held = path.Length == 1 ? value : Holding(path[1..], value);
        return new JsonObject { [name] = path[0].EndsWith(Entry) ? new JsonArray(Completed(name, (JsonObject)held!)) : held };
    }

    // A corner names both its figures, so a test of one of them gives the other a value that is always read.
    private static JsonObject Completed(string list, JsonObject entry)
    {
        if (list != "boundary") return entry;
        foreach (var figure in new[] { "latitude", "longitude" })
            if (!entry.ContainsKey(figure)) entry[figure] = 0;
        return entry;
    }

    private static JsonNode NumberFor(Described field, double value) =>
        field.Type == "wholeNumber" ? JsonValue.Create((long)value) : JsonValue.Create(value);

    private static JsonArray ListOf(string field, int entries) =>
        new([.. Enumerable.Range(0, entries).Select(_ => (JsonNode)Completed(field.Split('.')[^1], new JsonObject()))]);

    private static JsonObject WholeSubmission()
    {
        var submission = WillowBend.Submission();
        return JsonSerializer.SerializeToNode(
            submission with
            {
                Hazards = [.. submission.Hazards!.Select(hazard => hazard with { ReportedLevel = WillowBend.Word(WillowBend.HazardLevelNames[0]) })],
            },
            AsAFormIsPosted)!.AsObject();
    }

    private static bool Remove(JsonObject submission, string field)
    {
        var path = field.Split('.');
        JsonNode? holder = submission;
        foreach (var step in path[..^1])
            holder = step.EndsWith(Entry) ? holder![step.Replace(Entry, "")]![0] : holder![step];
        return holder!.AsObject().Remove(path[^1]);
    }

    private static Action Composing(JsonObject submission) => () => SubmissionFragmentComposer.Compose(
        SubmissionReader.Read(submission.ToJsonString()), WillowBend.KnownPredicates, WillowBend.KnownArchetypes,
        WillowBend.KnownVocabulary, WillowBend.ArrivedAt, elevation: null);

    private static bool IsRefused(JsonObject submission)
    {
        try
        {
            Composing(submission)();
            return false;
        }
        catch (SubmissionError)
        {
            return true;
        }
    }
}
