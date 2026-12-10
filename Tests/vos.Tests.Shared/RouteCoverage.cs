using System.Text.Json;

namespace vos.Tests.Shared;

public sealed record RouteExclusion(string Route, string Kind, string? Group = null, string? Reason = null);

public static class RouteCoverage
{
    public const string ExclusionsFile = "vos.Hypha/RoutesNoToolReaches.json";

    public const string AnyMethod = "ANY";

    public const string KeptForM3 = "Kept for M3";
    public const string Other = "Other";

    public static readonly IReadOnlyList<string> Kinds =
        [KeptForM3, "Signing in and credentials", "Called by a service", "Called by a browser page", Other];

    public static readonly IReadOnlyList<string> GroupsKeptForM3 =
        ["time", "states and ranges", "writes", "services", "model management", "operating reads", "watching"];

    public static IReadOnlyList<RouteExclusion> ShippedExclusions() =>
        Read(File.ReadAllText(Path.Combine(RepositoryRoot.Find(), ExclusionsFile)));

    public static IReadOnlyList<RouteExclusion> Read(string json) =>
        JsonSerializer.Deserialize<List<RouteExclusion>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    public static IEnumerable<string> BrokenStatements(IReadOnlyDictionary<string, IReadOnlyList<string>> routesStatedByTool) => [];

    public static IEnumerable<string> BrokenExclusions(
        IReadOnlyList<RouteExclusion> exclusions, IReadOnlyDictionary<string, IReadOnlyList<string>> routesStatedByTool) => [];

    public static IReadOnlyList<string> Missing(
        IEnumerable<string> routes,
        IReadOnlyDictionary<string, IReadOnlyList<string>> routesStatedByTool,
        IReadOnlyList<RouteExclusion> exclusions) => [];
}
