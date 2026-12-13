using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using vos.Hypha.Registry;
using vos.Pages;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Pages;

// Every path comes out of a page description, which is the model's data, so each is checked against PageReadRoutes before it is sent.
// An answer is kept for as long as the object lives and is never asked again, so one object serves one tool call, and a tool that reads after it writes makes a new one.
public sealed class MyceliumPageReads(MyceliumClient mycelium, PersonalDetails personal) : IPageReads
{
    public static async Task<MyceliumPageReads> WithholdingPersonalDetailsAsync(MyceliumClient mycelium) =>
        new(mycelium, await PersonalDetails.OfAsync(mycelium));

    public async Task<string> ThingAskedAsync(string thing)
    {
        var resolved = await new NameResolver(mycelium).FindThingAsync(await personal.ThingToAskAsync(mycelium, thing));
        if (!resolved.IsSuccess) throw new McpException(resolved.ErrorMessage ?? $"No Thing is named \"{thing}\".");
        personal.RefuseIfHeld(resolved.Id, thing, NameResolver.NoThingFoundWithName);
        return resolved.Id.ToString();
    }

    private readonly ConcurrentDictionary<string, Lazy<Task<SelectedThings>>> _selections = new();
    private readonly ConcurrentDictionary<(HttpMethod Method, string Path, string? BodyJson), Lazy<Task<string>>> _answers = new();

    // The reader reads a binding it could not ask as nothing, so the tool says from here what was refused.
    public ConcurrentQueue<string> Refused { get; } = new();

    public long? SequenceNumberLastRead { get; private set; }

    public Task<SelectedThings> SelectAsync(string selectorJson, CancellationToken cancellation) =>
        _selections.GetOrAdd(selectorJson, _ => new Lazy<Task<SelectedThings>>(() => SelectedAsync(selectorJson))).Value;

    private async Task<SelectedThings> SelectedAsync(string selectorJson)
    {
        var answer = await mycelium.ReadSelectionAsync(JsonNode.Parse(selectorJson)!);
        if (answer.TryGetProperty("watermark", out var watermark) && watermark.TryGetInt64(out var sequenceNumber)) SequenceNumberLastRead = sequenceNumber;
        var snapshot = answer.GetProperty("snapshot");
        return new SelectedThings(
            WithoutPersonalDetails(snapshot.GetProperty("things"), "Id"),
            WithoutPersonalDetails(snapshot.GetProperty("relationships"), "SubjectId", "TargetId"));
    }

    private string WithoutPersonalDetails(JsonElement listed, params string[] fieldsNamingAThing) =>
        !personal.MarksAny
            ? listed.GetRawText()
            : JsonSerializer.Serialize(listed.EnumerateArray()
                .Where(each => !fieldsNamingAThing.Any(field => personal.Holds(each.GetProperty(field).GetString() ?? ""))));

    public Task<string> GetAsync(string path, CancellationToken cancellation) =>
        Refusing(PageReadRoutes.RefusalToGet(path) ?? personal.RefusalToAsk(path, bodyJson: null))
        ?? AnswerWithoutPersonalDetailsAsync(AskedOnceAsync(HttpMethod.Get, path, bodyJson: null));

    public Task<string> PostAsync(string path, string bodyJson, CancellationToken cancellation) =>
        Refusing(PageReadRoutes.RefusalToPost(path) ?? personal.RefusalToAsk(path, bodyJson))
        ?? AnswerWithoutPersonalDetailsAsync(AskedOnceAsync(HttpMethod.Post, path, bodyJson));

    private async Task<string> AnswerWithoutPersonalDetailsAsync(Task<string> asked)
    {
        var answer = await asked;
        return personal.MarksAny ? personal.LeftOutOf(answer) : answer;
    }

    private Task<string> AskedOnceAsync(HttpMethod method, string path, string? bodyJson) =>
        _answers.GetOrAdd((method, path, bodyJson), _ => new Lazy<Task<string>>(() => mycelium.RequestAsync(method, path, bodyJson))).Value;

    private Task<string>? Refusing(string? refusal)
    {
        if (refusal is null) return null;
        Refused.Enqueue(refusal);
        return Task.FromException<string>(new InvalidOperationException(refusal));
    }
}
