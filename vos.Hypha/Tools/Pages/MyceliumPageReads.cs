using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    public async Task<string> ThingAskedAsync(string thing) => (await personal.ThingNotWithheldAsync(mycelium, thing)).ToString();

    private readonly ConcurrentDictionary<string, Lazy<Task<SelectedThings>>> _selections = new();
    private readonly ConcurrentDictionary<(HttpMethod Method, string Path, string? BodyJson), Lazy<Task<string>>> _answers = new();

    private readonly ConcurrentQueue<(RefusedRead Read, string Refusal)> _notSent = new();
    private Task<SelectedThings>? _lastSelected;

    // The reader reads a binding it could not ask as nothing, so the tool says from here what was refused.
    public IReadOnlyList<string> Refused => _notSent.Select(each => each.Refusal).Distinct().ToList();

    public long? SequenceNumberLastRead { get; private set; }

    public Task<SelectedThings> SelectAsync(string selectorJson, CancellationToken cancellation) =>
        _lastSelected = _selections.GetOrAdd(selectorJson, _ => new Lazy<Task<SelectedThings>>(() => SelectedAsync(selectorJson))).Value;

    // The reader selects the listed pages before it selects what the page itself is read from, so only its last selection is handed over.
    // A question that failed without an answer from the platform is left out, and the view says that it was not read.
    public async Task<HandedPage> HandedToAViewAsync(string pageId, IReadOnlyList<string?> scopeIds, string language, IReadOnlySet<string> thingsUsed)
    {
        var selected = await (_lastSelected ?? throw new InvalidOperationException("A page is handed over after it was read."));
        var answers = new List<HandedAnswer>();
        var refused = _notSent.Select(each => each.Read).Distinct().ToList();
        foreach (var ((method, path, bodyJson), asked) in _answers)
        {
            if (asked.Value.IsCompletedSuccessfully)
                answers.Add(new HandedAnswer(method.Method, path, bodyJson, await AnswerWithoutPersonalDetailsAsync(asked.Value)));
            else if (asked.Value.Exception?.InnerException is RequestRefusedException)
                refused.Add(new RefusedRead(method.Method, path, bodyJson));
        }
        return new HandedPage(
            pageId, scopeIds, language, NamingOnly(thingsUsed, selected.ThingsJson, "Id"),
            NamingOnly(thingsUsed, selected.RelationshipsJson, "SubjectId", "PredicateId", "TargetId"), answers, refused);
    }

    private static IReadOnlyList<JsonElement> NamingOnly(IReadOnlySet<string> things, string listedJson, params string[] fieldsNamingAThing) =>
        JsonElement.Parse(listedJson).EnumerateArray()
            .Where(each => fieldsNamingAThing.All(field => things.Contains(each.GetProperty(field).GetString()!)))
            .ToList();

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
                .Where(each => !fieldsNamingAThing.Any(field => personal.Holds(each.GetProperty(field).GetString()!))));

    public Task<string> GetAsync(string path, CancellationToken cancellation) =>
        Refusing(HttpMethod.Get, path, bodyJson: null, PageReadRoutes.RefusalToGet(path) ?? personal.RefusalToAsk(path, bodyJson: null))
        ?? AnswerWithoutPersonalDetailsAsync(AskedOnceAsync(HttpMethod.Get, path, bodyJson: null));

    public Task<string> PostAsync(string path, string bodyJson, CancellationToken cancellation) =>
        Refusing(HttpMethod.Post, path, bodyJson, PageReadRoutes.RefusalToPost(path) ?? personal.RefusalToAsk(path, bodyJson))
        ?? AnswerWithoutPersonalDetailsAsync(AskedOnceAsync(HttpMethod.Post, path, bodyJson));

    private async Task<string> AnswerWithoutPersonalDetailsAsync(Task<string> asked)
    {
        var answer = await asked;
        return personal.MarksAny ? personal.LeftOutOf(answer) : answer;
    }

    private Task<string> AskedOnceAsync(HttpMethod method, string path, string? bodyJson) =>
        _answers.GetOrAdd((method, path, bodyJson), _ => new Lazy<Task<string>>(() => mycelium.RequestAsync(method, path, bodyJson))).Value;

    private Task<string>? Refusing(HttpMethod method, string path, string? bodyJson, string? refusal)
    {
        if (refusal is null) return null;
        _notSent.Enqueue((new RefusedRead(method.Method, path, bodyJson), refusal));
        return Task.FromException<string>(new InvalidOperationException(refusal));
    }
}
