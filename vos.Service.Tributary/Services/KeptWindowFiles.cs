using System.Collections.Concurrent;
using System.Text.Json;

namespace vos.Service.Tributary.Services;

public sealed record KeptWindow(Guid BudgetId, long Version, IReadOnlyList<DateTimeOffset> Times);

public sealed class KeptWindowFiles(string directory)
{
    private sealed class KeptFile
    {
        public Lock Gate { get; } = new();
        public long WrittenVersion { get; set; }
    }

    private readonly ConcurrentDictionary<Guid, KeptFile> _files = new();

    // Copies are written after the ledger's lock is let go and can finish out of order, so an older one is skipped.
    public void Write(KeptWindow copy)
    {
        var file = _files.GetOrAdd(copy.BudgetId, _ => new KeptFile());
        lock (file.Gate)
        {
            if (copy.Version <= file.WrittenVersion) return;
            Directory.CreateDirectory(directory);
            var path = PathOf(copy.BudgetId);
            var written = path + ".new";
            File.WriteAllBytes(written, JsonSerializer.SerializeToUtf8Bytes(copy.Times.Select(time => time.ToUnixTimeMilliseconds())));
            File.Move(written, path, overwrite: true);
            file.WrittenVersion = copy.Version;
        }
    }

    public IReadOnlyList<DateTimeOffset> Read(Guid budgetId)
    {
        var path = PathOf(budgetId);
        if (!File.Exists(path)) return [];
        var milliseconds = JsonSerializer.Deserialize<long[]>(File.ReadAllBytes(path)) ?? [];
        return [.. milliseconds.Order().Select(DateTimeOffset.FromUnixTimeMilliseconds)];
    }

    private string PathOf(Guid budgetId) => Path.Combine(directory, budgetId + ".json");
}
