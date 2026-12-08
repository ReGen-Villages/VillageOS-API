using System.Text.Json;

namespace vos.Taproot;

public class StateCommandHandler
{
    private readonly TextWriter _writer;
    private readonly string _arg;
    private readonly MyceliumClient _client;
    private readonly NameResolver _resolver;
    private readonly Dictionary<string, Func<string[], Task>> _commandHandlers;

    public StateCommandHandler(string arg, TextWriter writer, MyceliumClient client)
    {
        _writer = writer;
        _arg = arg;
        _client = client;
        _resolver = new NameResolver(client);
        _commandHandlers = BuildCommandHandlers();
    }

    private Dictionary<string, Func<string[], Task>> BuildCommandHandlers() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["get"] = HandleGetAsync,
        ["relationship"] = HandleRelationshipAsync,
        ["history"] = HandleHistoryAsync,
        ["occurrences"] = HandleOccurrencesAsync,
        ["query"] = HandleQueryAsync,
        ["find"] = HandleQueryAsync
    };

    public async Task ExecuteAsync()
    {
        if (!CommandParser.TryParseSubcommand(_arg, out var subcommand, out var subArgs))
            throw new CommandRefusedException(Usage);

        await ExecuteSubcommandAsync(subcommand, subArgs);
    }

    private async Task ExecuteSubcommandAsync(string subcommand, string[] args)
    {
        if (_commandHandlers.TryGetValue(subcommand, out var handler))
            await handler(args);
        else
            await HandleGetAsync(new[] { subcommand }.Concat(args).ToArray());
    }

    private async Task HandleGetAsync(string[] args)
    {
        if (args.Length < 1)
            throw new CommandRefusedException("""
                Usage: state get <thing>
                   or: state <thing>
                """);

        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException(resolveResult.ErrorMessage);

        var result = await _client.GetStatesAsync(resolveResult.Id);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleRelationshipAsync(string[] args)
    {
        if (args.Length < 1 || !Guid.TryParse(args[0], out var relationshipId))
            throw new CommandRefusedException("Usage: state relationship <id>");

        CommandParser.WriteFormattedJson(_writer, await _client.GetRelationshipStatesAsync(relationshipId));
    }

    private async Task HandleHistoryAsync(string[] args)
    {
        if (args.Length < 1)
            throw new CommandRefusedException("""
                Usage: state history <thing> [start] [end]
                Each recorded change of state: when, what was entered and left, and why. A range keeps history only when it names a State Thing.
                """);

        var resolved = await _resolver.ResolveThingAsync(args[0]);
        if (!resolved.IsSuccess)
            throw new CommandRefusedException(resolved.ErrorMessage);
        var (from, to) = ParseWindow(args, 1);

        var answer = await _client.GetStateTransitionsAsync(resolved.Id, from, to);
        var thingName = answer.GetStringOrDefault("ThingName");
        var coverage = answer.GetProperty("Coverage");
        WriteWindow(coverage, $"{thingName}: state history");
        var rangesKeepingNoHistory = Names(coverage, "RangesKeepingNoHistory");
        if (rangesKeepingNoHistory.Length > 0)
            _writer.WriteLine($"Keeps no history: {rangesKeepingNoHistory}.");
        var transitions = Rows(answer, "Transitions");
        if (transitions.Count == 0)
        {
            _writer.WriteLine(Rows(coverage, "RangesKeepingHistory").Count == 0
                ? $"No range on {thingName} keeps state history."
                : "No state changes in the window.");
            return;
        }

        foreach (var transition in transitions)
        {
            var line = $"{transition.GetStringOrDefault("At")}  entered [{Names(transition, "Entered")}]  left [{Names(transition, "Exited")}]";
            var property = transition.GetStringOrDefault("TriggeringProperty", "");
            if (property.Length > 0)
                line += $"  ({property}: {Value(transition, "OldValue")} -> {Value(transition, "NewValue")})";
            _writer.WriteLine(line);
        }
    }

    private async Task HandleOccurrencesAsync(string[] args)
    {
        if (args.Length < 2)
            throw new CommandRefusedException("""
                Usage: state occurrences <thing> <state-name> [start] [end]
                Each recorded spell the thing has spent in the state.
                """);

        var resolved = await _resolver.ResolveThingAsync(args[0]);
        if (!resolved.IsSuccess)
            throw new CommandRefusedException(resolved.ErrorMessage);
        var (from, to) = ParseWindow(args, 2);

        var stateName = args[1];
        var answer = await _client.GetStateOccurrencesAsync(resolved.Id, stateName, from, to);
        var thingName = answer.GetStringOrDefault("ThingName");
        var coverage = answer.GetProperty("Coverage");
        WriteWindow(coverage, $"{thingName} in '{stateName}'");
        var occurrences = Rows(answer, "Occurrences");
        if (occurrences.Count == 0)
        {
            if (Rows(coverage, "RangesKeepingNoHistory").Any(range => range.GetString() == stateName))
                _writer.WriteLine($"'{stateName}' keeps no history on {thingName}.");
            else if (Rows(coverage, "RangesKeepingHistory").Any(range => range.GetString() == stateName))
                _writer.WriteLine($"Never in '{stateName}' in the window.");
            else
                throw new CommandRefusedException($"{thingName} has no range '{stateName}'.");
            return;
        }

        foreach (var occurrence in occurrences)
        {
            var exited = occurrence.GetStringOrDefault("ExitedAt", "");
            _writer.WriteLine($"{occurrence.GetStringOrDefault("EnteredAt")} -> {(exited.Length > 0 ? exited : "still in it")}");
        }
    }

    private static (DateTime? From, DateTime? To) ParseWindow(string[] args, int startIndex)
    {
        DateTime? from = null;
        DateTime? to = null;
        for (var index = startIndex; index < args.Length && index < startIndex + 2; index++)
        {
            if (!Timestamps.TryParse(args[index], out var parsed))
                throw new CommandRefusedException($"Invalid timestamp: {args[index]}{Environment.NewLine}{Timestamps.ExpectedForm}");
            if (index == startIndex) from = parsed;
            else to = parsed;
        }
        return (from, to);
    }

    private void WriteWindow(JsonElement coverage, string heading) =>
        _writer.WriteLine($"{heading} from {coverage.GetStringOrDefault("From")} to {coverage.GetStringOrDefault("To")}");

    private static List<JsonElement> Rows(JsonElement answer, string name) =>
        answer.TryGetProperty(name, out var rows) && rows.ValueKind == JsonValueKind.Array
            ? rows.EnumerateArray().ToList()
            : [];

    private static string Names(JsonElement element, string name) =>
        string.Join(", ", Rows(element, name).Select(state => state.GetString()));

    private static string Value(JsonElement transition, string name) =>
        transition.TryGetProperty(name, out var value) ? value.FormatPropertyValue() : "";

    private async Task HandleQueryAsync(string[] args)
    {
        if (args.Length < 1)
            throw new CommandRefusedException("""
                Usage: state query <state-name> [--type=<kind>] [--also-in=a,b] [--not-in=c] [--within=<thing>]
                                               [--limit=N] [--properties=a,b] [--include-archetypes] [--count]

                Find the things currently in the specified state.
                The kinds those things are — the archetypes — are left out unless --include-archetypes asks for them.
                --count answers how many, and none of the things themselves.
                """);

        var options = args.Skip(1).ToArray();
        StateListNarrowing? narrowing = null;
        if (options.Length > 0)
        {
            Guid? within = null;
            if (CommandOptions.Value(options, "--within") is { } container)
            {
                var resolved = await _resolver.ResolveThingAsync(container);
                if (!resolved.IsSuccess)
                    throw new CommandRefusedException(resolved.ErrorMessage);
                within = resolved.Id;
            }

            narrowing = new StateListNarrowing(
                AlsoIn: CommandOptions.Value(options, "--also-in"),
                NotIn: CommandOptions.Value(options, "--not-in"),
                Type: CommandOptions.Value(options, "--type"),
                Within: within,
                IncludeArchetypes: CommandOptions.Has(options, "--include-archetypes"),
                Limit: CommandOptions.Number(options, "--limit"),
                Properties: CommandOptions.Value(options, "--properties"),
                CountOnly: CommandOptions.Has(options, "--count"));
        }

        var result = await _client.GetThingsInStateAsync(args[0], narrowing);
        if (result.ValueKind == JsonValueKind.Object && result.TryGetProperty("Count", out var count) && count.ValueKind == JsonValueKind.Number)
            _writer.WriteLine($"{count.GetInt32()} thing(s) in state '{args[0]}'.");
        else
            CommandParser.WriteFormattedJson(_writer, result);
    }

    private const string Usage = """
        State query commands:

          state get <thing>
          state <thing>
            Get current states for a thing (evaluates all ranges).

          state relationship <id>
            Get current states for a relationship (its own ranges).

          state history <thing> [start] [end]
            Each recorded change of state: when, what was entered and left, and why. Names the ranges that keep no history.

          state occurrences <thing> <state-name> [start] [end]
            Each recorded spell the thing has spent in the state.

          state query <state-name> [--type=<kind>] [--also-in=a,b] [--not-in=c] [--within=<thing>]
                                   [--limit=N] [--properties=a,b] [--include-archetypes] [--count]
          state find <state-name>
            Find the things currently in the specified state, narrowed as the options say.
            The kinds those things are — the archetypes — are left out unless asked for; --count answers how many.

        Note: <thing> can be a GUID or a unique name.
        """;
}
