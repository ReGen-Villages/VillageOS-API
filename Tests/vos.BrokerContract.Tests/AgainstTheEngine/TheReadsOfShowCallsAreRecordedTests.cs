using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using vos.StableIdentifiers;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public sealed class RecordsShowCallsFactAttribute : FactAttribute
{
    public const string FileVariable = "VOS_SHOW_CALLS_RECORDING_FILE";

    public RecordsShowCallsFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(FileVariable)))
            Skip = $"Writes the recording Tests/vos.Hypha.Tests/README.md describes, only where {FileVariable} names its file.";
    }
}

public class TheReadsOfShowCallsAreRecordedTests
{
    private static readonly Guid SouthSlope = Guid.Parse("90598a37-60b6-5172-922b-43809f17a4b1");
    private static readonly Guid Echo = Guid.Parse("935ecacf-0bab-5e00-82d0-9d68f5843e1c");
    private static readonly Guid SouthPond = Guid.Parse("68a9268c-4e88-51a4-bb2a-5e2d5522214c");
    private static readonly Guid Notifies = Guid.Parse("56971df0-b677-5202-913c-046319ce5260");
    private static readonly Guid DrainsInto = Guid.Parse("77707b88-fbc1-5594-947b-7085701148f9");

    private static readonly JsonSerializerOptions AsTheRecordingIsWritten =
        new() { WriteIndented = true, IndentSize = 1, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [RecordsShowCallsFact]
    public async Task The_reads_show_calls_makes_on_the_test_seed_are_written_to_the_file_named()
    {
        var engine = new TheEngine { SeedFile = TestSeeds.Catchments };
        await engine.InitializeAsync();
        try
        {
            // The engine calls only the connection a predicate names along notifies, and no predicate in the seed names echo.
            await engine.DeclareAsync("drainsInto", identifier: DrainsInto);
            await engine.RelateAsync(DrainsInto, Notifies, Echo);
            await engine.RelateAsync(SouthSlope, DrainsInto, SouthPond);
            var reads = new ReadsTheToolMade(engine.Transport);
            await using var server = await HyphaAgainstTheEngine.StartAsync(engine, "viewer", reads);

            await Settle.UntilAsync(
                async () =>
                {
                    reads.Forget();
                    return (await StatesOfTheCallsAsync(server)).SequenceEqual(["Failed", "Pending"]);
                },
                "the call along echo has failed and the call the catchment's state started is waiting");

            await File.WriteAllTextAsync(
                Environment.GetEnvironmentVariable(RecordsShowCallsFactAttribute.FileVariable)!, Recording(reads) + "\n");
        }
        finally
        {
            await engine.DisposeAsync();
        }
    }

    private static async Task<IEnumerable<string?>> StatesOfTheCallsAsync(HyphaAgainstTheEngine server)
    {
        var answer = await server.CallAsync("show_calls", new() { ["thing"] = SouthSlope.ToString() });
        answer.IsError.Should().BeFalse(answer.Text);
        return answer.Structured.GetProperty("calls").EnumerateArray().Select(call => call.GetProperty("state").GetString()).Order();
    }

    private static string Recording(ReadsTheToolMade reads)
    {
        reads.Selections.Should().HaveCount(2, "the recording holds a first and a second selection");
        var (first, second) = (reads.Selections[0], reads.Selections[1]);
        var recording = new JsonObject
        {
            ["recordingOf"] = "Catchments.seed.json, with one relationship written along drainsInto, a predicate that notifies the connection echo",
            ["thing"] = SouthSlope.ToString(),
            ["firstSelection"] = first.Answer,
            ["secondSelection"] = second.Answer,
            ["relationships"] = new JsonObject(reads.Relationships.Select(read => KeyValuePair.Create(read.Key, (JsonNode?)read.Value))),
            ["firstSelector"] = first.Selector,
            ["secondSelector"] = second.Selector,
        };
        return Written(recording);
    }

    // The engine answers in no fixed order, so the identifiers are made stable first and everything is then sorted by them.
    internal static string Written(JsonObject recording)
    {
        var stable = WithTheSameIdentifiersEachTime(recording);
        foreach (var selection in new[] { "firstSelection", "secondSelection" }) InTheOrderOfIdentifiers(stable[selection]!["snapshot"]!);
        foreach (var selector in new[] { "firstSelector", "secondSelector" })
            stable[selector]!["ids"] = Sorted(stable[selector]!["ids"]!.AsArray());
        stable["relationships"] = new JsonObject(stable["relationships"]!.AsObject()
            .OrderBy(read => read.Key, StringComparer.Ordinal)
            .Select(read => KeyValuePair.Create(read.Key, read.Value?.DeepClone())));
        return stable.ToJsonString(AsTheRecordingIsWritten);
    }

    private static void InTheOrderOfIdentifiers(JsonNode snapshot)
    {
        foreach (var kind in new[] { "things", "relationships" })
            snapshot[kind] = new JsonArray([.. snapshot[kind]!.AsArray()
                .OrderBy(each => each!["Id"]!.GetValue<string>(), StringComparer.Ordinal).Select(each => each!.DeepClone())]);
        foreach (var thing in snapshot["things"]!.AsArray())
            if (thing!["Relationships"] is JsonArray relationships) thing["Relationships"] = Sorted(relationships);
    }

    private static JsonArray Sorted(JsonArray identifiers) =>
        [.. identifiers.Select(id => id!.GetValue<string>()).Order(StringComparer.Ordinal).Select(id => (JsonNode)id)];

    // Mycelium gives each relationship it makes, and the key that writes it, a new identifier at every start, so each
    // relationship is written as one derived from what it joins, and the key as one fixed identifier.
    private static JsonNode WithTheSameIdentifiersEachTime(JsonObject recording)
    {
        var seed = File.ReadAllText(TestSeeds.Catchments);
        var written = recording.ToJsonString();
        foreach (var relationship in new[] { "firstSelection", "secondSelection" }
                     .SelectMany(selection => recording[selection]!["snapshot"]!["relationships"]!.AsArray()))
        {
            string Held(string field) => relationship![field]!.GetValue<string>();
            if (!seed.Contains(Held("Id")))
                written = written.Replace(Held("Id"),
                    StableIdentifier.DeriveVersion5(Guid.Parse(Held("SubjectId")), $"{Held("PredicateId")} {Held("TargetId")}").ToString());
            if (relationship!["MadeBy"]?.GetValue<string>() is { } key && !seed.Contains(key))
                written = written.Replace(key, TheKeyThatWroteTheRecording.ToString());
        }
        return JsonNode.Parse(written)!;
    }

    private static readonly Guid TheKeyThatWroteTheRecording = StableIdentifier.DeriveVersion5(SouthSlope, "the key that wrote the recording");
}
