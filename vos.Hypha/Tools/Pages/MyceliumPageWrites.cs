using System.Text.Json;
using System.Text.Json.Nodes;
using vos.Hypha.Registry;
using vos.Pages;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Pages;

// Every path and identifier a press sends comes out of a page description, which is the model's data, so each is checked again here as it is sent.
public sealed class MyceliumPageWrites(MyceliumClient mycelium, ActivityReport report, string reason) : IPageWrites
{
    private readonly List<Task<bool>> _reports = [];

    public long? SequenceNumberOfTheStamp { get; private set; }

    public async Task<bool> EveryReportTakenAsync() => (await Task.WhenAll(_reports)).All(taken => taken);

    // Checked over the whole press first, so a press is refused before any of its writes is sent.
    public static string? RefusalToSend(JsonArray writes)
    {
        foreach (var write in writes)
        {
            var refusal = (string?)write?["write"] switch
            {
                "post" => PageReadRoutes.RefusalToPress(RouteOf((string?)write!["via"] ?? "")),
                "relate" => RefusalOfIdentifiers(write!, ("subjectId", "row"), ("predicateId", "predicate"), ("targetId", "Thing the row is related to")),
                "stamp" => RefusalOfIdentifiers(write!, ("thingId", "row")),
                var other => $"A press makes no write of this kind: {QuotedText.Of(other)}",
            };
            if (refusal is not null) return refusal;
        }
        return null;
    }

    // As Tendril routes a post: a `via` written as a path is a platform route, and any other names an endpoint.
    private static string RouteOf(string via) => via.StartsWith('/') ? via : "/api/endpoints/" + via;

    private static string? RefusalOfIdentifiers(JsonNode write, params (string Field, string What)[] fields)
    {
        foreach (var (field, what) in fields)
        {
            var asked = write[field] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
            if (!Guid.TryParseExact(asked, "D", out _)) return NotAnIdentifier(what, asked);
        }
        return null;
    }

    private static string NotAnIdentifier(string what, string? asked) =>
        $"The {what} of this press is not an identifier, so nothing is sent: {QuotedText.Of(asked)}";

    public async Task<string> PressAsync(string path, string bodyJson)
    {
        if (PageReadRoutes.RefusalToPress(path) is { } refusal) throw new InvalidOperationException(refusal);
        try
        {
            // The broker ends a call to a service after a limit of its own, but a promotion runs until every reading is copied.
            return PageReadRoutes.IsPressedOnThePlatform(path)
                ? await mycelium.RequestWithNoTimeLimitAsync(HttpMethod.Post, path, bodyJson)
                : await mycelium.RequestAsync(HttpMethod.Post, path, bodyJson);
        }
        catch (RequestRefusedException refused) when (LinesToChooseIn(refused.Body) is not null)
        {
            return refused.Body;
        }
    }

    public static JsonArray? LinesToChooseIn(string answerJson)
    {
        try
        {
            return JsonNode.Parse(answerJson) is JsonObject answer && answer["toChoose"] is JsonArray { Count: > 0 } lines ? lines : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task RelateAsync(string subjectId, string predicateId, string targetId)
    {
        var subject = Identifier(subjectId, "row");
        var target = Identifier(targetId, "Thing the row is related to");
        var predicate = Identifier(predicateId, "predicate");
        await ReportedAsync($"relate Thing {subject} to Thing {target}", () => mycelium.CreateRelationshipAsync(subject, predicate, target));
    }

    public async Task StampAsync(string thingId, string property, string at)
    {
        var thing = Identifier(thingId, "row");
        await ReportedAsync(
            $"set property {QuotedText.Of(property)} on Thing {thing}",
            async () => SequenceNumberOfTheStamp = await mycelium.WriteFactAsync(thing, property, at));
    }

    public void RecordAction(string description, bool succeeded) => _reports.Add(report.ReportAsync(WithTheReason(description), succeeded));

    private async Task ReportedAsync(string description, Func<Task> write)
    {
        var succeeded = false;
        try
        {
            await write();
            succeeded = true;
        }
        finally
        {
            RecordAction(description, succeeded);
        }
    }

    private string WithTheReason(string description) => $"{description}, through an assistant, because: {QuotedText.Of(reason)}";

    private static Guid Identifier(string asked, string what) =>
        Guid.TryParseExact(asked, "D", out var identifier) ? identifier : throw new InvalidOperationException(NotAnIdentifier(what, asked));
}
