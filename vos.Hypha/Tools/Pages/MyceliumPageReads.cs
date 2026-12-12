using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using vos.Pages;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Pages;

// Every path comes out of a page description, which is the model's data, so each is checked against PageReadRoutes before it is sent.
// An answer is kept for as long as the object lives and is never asked again, so one object serves one tool call, and a tool that reads after it writes makes a new one.
public sealed class MyceliumPageReads(MyceliumClient mycelium) : IPageReads
{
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
        return new SelectedThings(snapshot.GetProperty("things").GetRawText(), snapshot.GetProperty("relationships").GetRawText());
    }

    public Task<string> GetAsync(string path, CancellationToken cancellation) =>
        Refusing(PageReadRoutes.RefusalToGet(path)) ?? AskedOnceAsync(HttpMethod.Get, path, bodyJson: null);

    public Task<string> PostAsync(string path, string bodyJson, CancellationToken cancellation) =>
        Refusing(PageReadRoutes.RefusalToPost(path)) ?? AskedOnceAsync(HttpMethod.Post, path, bodyJson);

    private Task<string> AskedOnceAsync(HttpMethod method, string path, string? bodyJson) =>
        _answers.GetOrAdd((method, path, bodyJson), _ => new Lazy<Task<string>>(() => mycelium.RequestAsync(method, path, bodyJson))).Value;

    private Task<string>? Refusing(string? refusal)
    {
        if (refusal is null) return null;
        Refused.Enqueue(refusal);
        return Task.FromException<string>(new InvalidOperationException(refusal));
    }
}
