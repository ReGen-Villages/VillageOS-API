using System.Text.Json;
using System.Text.Json.Nodes;

namespace vos.PlatformClient;

public static class HistoryByPeriod
{
    private static readonly string[] Periods = ["Hour", "Day", "Month", "Year"];
    private static readonly string[] Functions = ["Average", "Min", "Max", "Sum", "Count"];

    public static JsonObject StepOf(string period, string function) => new()
    {
        ["Fold"] = OneOf(Periods, period) ?? throw new ArgumentException("by is hour, day, month or year."),
        ["Function"] = OneOf(Functions, function) ?? throw new ArgumentException("function is Average, Min, Max, Sum or Count."),
    };

    // The platform works out periods only back from its own present time, so the window is measured from there.
    public static async Task<JsonElement> ReadAsync(
        MyceliumClient mycelium, Guid thing, string property, DateTime from, JsonObject step)
    {
        var now = (await mycelium.GetPlatformTimeAsync()).GetProperty("Now").GetDateTimeOffset().UtcDateTime;
        var seconds = Math.Ceiling((now - Timestamps.InUniversalTime(from)).TotalSeconds);
        if (seconds <= 0)
            throw new ArgumentException("The window ends before it begins: its start is not before the platform's present time.");
        if (seconds > int.MaxValue)
            throw new ArgumentException("The start is further back than the platform works out periods for.");

        return await mycelium.ReduceHistoryAsync(new JsonObject
        {
            ["ThingId"] = thing.ToString(),
            ["Property"] = property,
            ["WindowSeconds"] = (int)seconds,
            ["Steps"] = new JsonArray(step),
        });
    }

    private static string? OneOf(string[] words, string asked) =>
        words.FirstOrDefault(word => word.Equals(asked, StringComparison.OrdinalIgnoreCase));
}
