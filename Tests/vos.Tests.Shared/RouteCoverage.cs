using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;

namespace vos.Tests.Shared;

public sealed record RouteExclusion(
    string Route, string Kind, string? Group = null, string? Reason = null, int? NotOnMyceliumYet = null, int? LeavingMycelium = null);

public sealed record ListedRoute(string ListedBy, string Route, int? NotOnMyceliumYet = null, int? LeavingMycelium = null);

public static class RouteCoverage
{
    public static IEnumerable<ListedRoute> Listed(IEnumerable<RouteExclusion> exclusions) =>
        exclusions.Select(exclusion => new ListedRoute(
            ExclusionsFile, exclusion.Route, exclusion.NotOnMyceliumYet, exclusion.LeavingMycelium));

    public static IEnumerable<string> BrokenMarks(IEnumerable<ListedRoute> listed)
    {
        foreach (var entry in listed)
        {
            if (entry.NotOnMyceliumYet is not null && entry.LeavingMycelium is not null)
                yield return $"{entry.ListedBy} marks {entry.Route} both as not on Mycelium yet and as leaving it.";
            else if ((entry.NotOnMyceliumYet ?? entry.LeavingMycelium) is <= 0)
                yield return $"{entry.ListedBy} marks {entry.Route} with no work item number.";
        }
    }

    public static IEnumerable<string> NotOnMycelium(IEnumerable<string> routes, IEnumerable<ListedRoute> listed)
    {
        var answered = routes.ToHashSet();
        return listed
            .Where(entry => entry.NotOnMyceliumYet is null && entry.LeavingMycelium is null && !answered.Contains(entry.Route))
            .Select(entry => $"{entry.ListedBy} names {entry.Route}, which Mycelium does not have. Remove it, or mark it with the work item that adds or removes the route.");
    }

    public static IEnumerable<string> MarksToRemove(IEnumerable<string> routes, IEnumerable<ListedRoute> listed)
    {
        var answered = routes.ToHashSet();
        foreach (var entry in listed)
        {
            if (entry.NotOnMyceliumYet is not null && answered.Contains(entry.Route))
                yield return $"{entry.ListedBy} marks {entry.Route} as not on Mycelium yet (#{entry.NotOnMyceliumYet}), and Mycelium has it. Remove the mark.";
            if (entry.LeavingMycelium is not null && !answered.Contains(entry.Route))
                yield return $"{entry.ListedBy} marks {entry.Route} as leaving Mycelium (#{entry.LeavingMycelium}), and it has left. Remove the entry.";
        }
    }

    private const string ExclusionsFile = "vos.Hypha/RoutesNoToolReaches.json";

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

    private static readonly Regex StatedRoute = new(@"^(GET|POST|PUT|PATCH|DELETE) /api/\S*$", RegexOptions.CultureInvariant);

    public static IEnumerable<string> BrokenStatements(IReadOnlyDictionary<string, IReadOnlyList<string>> routesStatedByTool)
    {
        foreach (var (tool, routes) in routesStatedByTool)
        {
            if (routes.Count == 0)
                yield return $"The tool {tool} states no route it reaches.";
            foreach (var route in routes.Where(route => !StatedRoute.IsMatch(route)))
                yield return $"The tool {tool} states \"{route}\", which is not a method followed by a path under /api/.";
        }
    }

    public static IEnumerable<string> BrokenExclusions(
        IReadOnlyList<RouteExclusion> exclusions, IReadOnlyDictionary<string, IReadOnlyList<string>> routesStatedByTool)
    {
        foreach (var exclusion in exclusions)
        {
            if (!Kinds.Contains(exclusion.Kind))
                yield return $"The exclusion of {exclusion.Route} names the kind \"{exclusion.Kind}\", which is not one of: {string.Join(", ", Kinds)}.";
            else if (exclusion.Kind == KeptForM3 && string.IsNullOrWhiteSpace(exclusion.Group))
                yield return $"The exclusion of {exclusion.Route} is kept for M3 and names no group.";
            else if (exclusion.Kind == KeptForM3 && !GroupsKeptForM3.Contains(exclusion.Group!))
                yield return $"The exclusion of {exclusion.Route} is kept for M3 in the group \"{exclusion.Group}\", which is not one of: {string.Join(", ", GroupsKeptForM3)}.";
            else if (exclusion.Kind == Other && string.IsNullOrWhiteSpace(exclusion.Reason))
                yield return $"The exclusion of {exclusion.Route} is of the kind {Other} and gives no reason.";
        }

        foreach (var twice in exclusions.GroupBy(exclusion => exclusion.Route).Where(entries => entries.Count() > 1))
            yield return $"The route {twice.Key} is excluded twice.";

        var excluded = exclusions.Select(exclusion => exclusion.Route).ToHashSet();
        foreach (var (tool, routes) in routesStatedByTool)
            foreach (var route in routes.Where(excluded.Contains))
                yield return $"The route {route} is stated by the tool {tool} and also excluded.";
    }

    public static IReadOnlyList<string> Missing(
        IEnumerable<string> routes,
        IReadOnlyDictionary<string, IReadOnlyList<string>> routesStatedByTool,
        IReadOnlyList<RouteExclusion> exclusions)
    {
        var accountedFor = routesStatedByTool.Values.SelectMany(stated => stated)
            .Concat(exclusions.Select(exclusion => exclusion.Route))
            .ToHashSet();
        return routes.Where(route => !accountedFor.Contains(route)).ToList();
    }

    public static bool IsReachedBy(string stated, (string Method, string Path) call)
    {
        var (method, template) = (stated.Split(' ', 2)[0], stated.Split(' ', 2)[1]);
        return method == call.Method
               && new TemplateMatcher(TemplateParser.Parse(template.TrimStart('/')), new RouteValueDictionary())
                   .TryMatch(new PathString(call.Path), new RouteValueDictionary());
    }
}
