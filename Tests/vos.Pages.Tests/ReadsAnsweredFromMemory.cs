using System.Collections.Concurrent;
using System.Text.Json;

namespace vos.Pages.Tests;

// Answers every selector with the whole hand-built model and keeps what it was asked.
internal sealed class ReadsAnsweredFromMemory(SelectedThings? model = null) : IPageReads
{
    private readonly SelectedThings _selected = model ?? HandBuiltModel.Selected();

    public ConcurrentQueue<string> Selectors { get; } = new();
    public ConcurrentQueue<string> Got { get; } = new();
    public ConcurrentQueue<(string Path, string BodyJson)> Posted { get; } = new();
    public int ReservoirsRunningLow { get; init; } = 2;
    public string[] ReservoirsListedAsRunningLow { get; init; } = [];
    public Dictionary<string, string> GetAnswers { get; init; } = [];
    public Dictionary<string, string> PostAnswers { get; init; } = [];
    public Task EachReadWaitsFor { get; init; } = Task.CompletedTask;

    public Task<SelectedThings> SelectAsync(string selectorJson, CancellationToken cancellation)
    {
        Selectors.Enqueue(selectorJson);
        return Task.FromResult(_selected);
    }

    public async Task<string> GetAsync(string path, CancellationToken cancellation)
    {
        Got.Enqueue(path);
        await EachReadWaitsFor;
        if (GetAnswers.TryGetValue(path, out var answer)) return answer;
        if (path.StartsWith($"/api/states/{HandBuiltModel.RunningLow}/things", StringComparison.Ordinal))
            return path.Contains("countOnly=true", StringComparison.Ordinal)
                ? JsonSerializer.Serialize(new { StateName = HandBuiltModel.RunningLow, Count = ReservoirsRunningLow })
                : JsonSerializer.Serialize(new
                {
                    StateName = HandBuiltModel.RunningLow,
                    Things = ReservoirsListedAsRunningLow
                        .Where(reservoir => !path.Contains("thing=", StringComparison.Ordinal) || path.Contains($"thing={reservoir}", StringComparison.Ordinal))
                        .Select(reservoir => new { Id = reservoir, Name = "Reservoir" }),
                });
        if (path == $"/api/things/{HandBuiltModel.ReservoirKindId}/ranges")
            return JsonSerializer.Serialize(new
            {
                ThingId = HandBuiltModel.ReservoirKindId,
                ThingName = "Reservoir",
                OwnRanges = new[] { new { Name = HandBuiltModel.RunningLow } },
                InheritedRanges = Array.Empty<object>(),
            });
        throw new HttpRequestException($"The hand-built model answers nothing at {path}");
    }

    public Task<string> PostAsync(string path, string bodyJson, CancellationToken cancellation)
    {
        Posted.Enqueue((path, bodyJson));
        if (PostAnswers.TryGetValue(path, out var answer)) return Task.FromResult(answer);
        throw new HttpRequestException($"The hand-built model answers nothing at {path}");
    }
}
