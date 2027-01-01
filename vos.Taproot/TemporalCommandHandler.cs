using System.Text.Json;
using System.Text.Json.Nodes;

namespace vos.Taproot;

public class TemporalCommandHandler
{
    private readonly TextWriter _writer;
    private readonly string _arg;
    private readonly MyceliumClient _client;
    private readonly NameResolver _resolver;
    private readonly Dictionary<string, Func<string[], Task>> _commandHandlers;

    public TemporalCommandHandler(string arg, TextWriter writer, MyceliumClient client)
    {
        _writer = writer;
        _arg = arg;
        _client = client;
        _resolver = new NameResolver(client);
        _commandHandlers = BuildCommandHandlers();
    }

    private Dictionary<string, Func<string[], Task>> BuildCommandHandlers() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["snapshot"] = HandleSnapshotAsync,
        ["history"] = HandleHistoryAsync,
        ["at"] = HandleAtAsync,
        ["changes"] = HandleChangesAsync,
        ["mutations"] = HandleMutationsAsync
    };

    public async Task ExecuteAsync()
    {
        await Subcommands.RunAsync(_arg, _commandHandlers, Usage);
    }

    private async Task HandleSnapshotAsync(string[] args)
    {
        var timestamp = args.Length > 0 ? ParseTimestampOrNow(args[0]) : null;
        var result = await _client.GetModelAtTimeAsync(timestamp);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleHistoryAsync(string[] args)
    {
        var words = WordsBeside(args, "--limit=", "--by=", "--function=");
        if (words.Length < 2)
            throw new CommandRefusedException(
                "Usage: temporal history <thing> <property-name> [startTime] [endTime] [--limit=N] [--by=<period> --function=<function>]");

        var timeRange = TimeArguments.Window(words, 2);
        var limit = LimitIn(args);
        var step = StepIn(args, timeRange, limit);
        var thing = await ThingAsync(words[0]);

        CommandParser.WriteFormattedJson(_writer,
            step is not null ? await HistoryByPeriod.ReadAsync(_client, thing, words[1], timeRange.Start!.Value, step)
            : limit is not null ? await _client.GetPropertyHistoryAsync(thing, words[1], timeRange.Start, timeRange.End, limit)
            : await _client.GetPropertyVersionsAsync(thing, words[1], timeRange.Start, timeRange.End));
    }

    private static JsonObject? StepIn(string[] args, (DateTime? Start, DateTime? End) timeRange, int? limit)
    {
        var period = CommandOptions.Value(args, "--by");
        var function = CommandOptions.Value(args, "--function");
        if (period is null && function is null) return null;
        if (period is null) throw new CommandRefusedException("Give --by beside --function: hour, day, month or year.");
        if (function is null) throw new CommandRefusedException("Give --function beside --by: Average, Min, Max, Sum or Count.");
        if (limit is not null) throw new CommandRefusedException("Leave out --limit beside --by. Every period since the start is printed.");
        if (timeRange.Start is null) throw new CommandRefusedException("Give a start time beside --by, to say where the periods begin.");
        if (timeRange.End is not null)
            throw new CommandRefusedException("The platform works out periods only up to now. Leave out the end time, or leave out --by.");

        return HistoryByPeriod.StepOf(period, function);
    }

    private async Task HandleAtAsync(string[] args)
    {
        var words = WordsBeside(args, "--inherited", "--deleted");
        if (words.Length < 2)
            throw new CommandRefusedException("Usage: temporal at <thing> <timestamp> [--inherited] [--deleted]");

        var inherited = CommandOptions.Has(args, "--inherited");
        var deleted = CommandOptions.Has(args, "--deleted");
        var timestamp = ParseTimestampOrNow(words[1]);
        if (timestamp is null && (inherited || deleted))
            throw new CommandRefusedException("--inherited and --deleted need a past instant, not 'now'.");

        Task<JsonElement?> ThenAsync(Guid each) => deleted
            ? _client.GetThingAtTimeEvenIfDeletedSinceAsync(each, timestamp!.Value)
            : _client.GetThingAtTimeAsync(each, timestamp);

        var thing = await ThingAsync(words[0]);
        var then = await ThenAsync(thing) ?? throw new CommandRefusedException($"Thing not found: {thing}");
        CommandParser.WriteFormattedJson(_writer, inherited ? await WithInheritedValuesAsync(thing, then, ThenAsync) : then);
    }

    private async Task<JsonElement> WithInheritedValuesAsync(Guid thing, JsonElement then, Func<Guid, Task<JsonElement?>> thenAsync)
    {
        var isPredicates = (await _client.GetThingByNameAsync("is")).Identifiers;
        var kinds = await PastThings.KindsAboveAsync(thing, then, isPredicates, thenAsync);
        var propertiesNow = await ThingReads.UnlessNotFound(_client.GetPropertiesAsync(thing));
        var workedOut = await PastThings.WorkedOutAsync(_client, propertiesNow, kinds);
        var inherited = PastThings.ValuesOf(then, kinds)
            .Where(value => value.InheritedFromName is not null && !workedOut.Contains(value.Name));

        var printed = JsonObject.Create(then)!;
        printed["InheritedValues"] = JsonSerializer.SerializeToNode(inherited);
        printed["KeepsNoPastValue"] = JsonSerializer.SerializeToNode(workedOut.Order(StringComparer.Ordinal));
        printed["AKindCouldNotBeRead"] = kinds.OneIsMissing;
        return JsonSerializer.SerializeToElement(printed);
    }

    private async Task HandleChangesAsync(string[] args)
    {
        var words = WordsBeside(args, "--things=", "--kind=", "--within=", "--properties=", "--predicates=", "--limit=");
        if (words.Length != 1)
            throw new CommandRefusedException(
                "Usage: temporal changes <since> --things=a,b | --kind=<kind> [--within=<thing>] [--properties=a,b] [--predicates=a,b] [--limit=N]");

        var since = TimeArguments.Instant(words[0]);
        var limit = LimitIn(args);
        var named = NamesIn(args, "--things");
        var kind = CommandOptions.Value(args, "--kind");
        var within = CommandOptions.Value(args, "--within");
        if ((named.Length > 0) == (kind is not null))
            throw new CommandRefusedException("Say which Things to look at, with --things or with --kind, and only one of them.");
        if (within is not null && kind is null)
            throw new CommandRefusedException("Give --kind beside --within.");
        if (named.Length > ChangeReads.MostThings)
            throw new CommandRefusedException($"{TooManyThings} Name fewer.");

        var things = kind is null ? await ThingsAsync(named) : await ThingsOfKindAsync(kind, within);
        var predicates = await ChangeReads.PredicatesNamedAsync(_client, NamesIn(args, "--predicates"));
        IReadOnlyList<string> properties = NamesIn(args, "--properties");
        if (properties.Count == 0 && predicates.Count == 0)
            properties = kind is null
                ? await ChangeReads.PropertiesDeclaredForAsync(_client, things)
                : await ChangeReads.PropertiesDeclaredByAsync(_client, kind);
        if (properties.Count == 0 && predicates.Count == 0)
            throw new CommandRefusedException("These Things and their kinds declare no property. Name some with --properties or --predicates.");

        CommandParser.WriteFormattedJson(_writer, await ChangeReads.ListAsync(_client, since, things, properties, predicates.Keys, limit));
    }

    private static readonly string TooManyThings = $"The platform lists changes for at most {ChangeReads.MostThings:N0} Things in one request.";

    private async Task<IReadOnlyList<Guid>> ThingsAsync(string[] named)
    {
        var things = new List<Guid>();
        foreach (var name in named)
            things.Add(await ThingAsync(name));
        return things;
    }

    private async Task<IReadOnlyList<Guid>> ThingsOfKindAsync(string kind, string? within)
    {
        Guid? container = within is null ? null : await ThingAsync(within);
        var listed = await _client.GetThingsAsync(new ThingListNarrowing(Type: kind, Within: container, Limit: ChangeReads.MostThings + 1));
        var things = listed.EnumerateArray().Select(thing => thing.GetProperty("Id").GetGuid()).ToList();
        if (things.Count == 0)
            throw new CommandRefusedException($"No Thing of kind '{kind}' was found.");
        if (things.Count > ChangeReads.MostThings)
            throw new CommandRefusedException($"{TooManyThings} '{kind}' has more. Narrow it with --within, or name the Things with --things.");
        return things;
    }

    private async Task<Guid> ThingAsync(string nameOrId)
    {
        var resolved = await _resolver.ResolveThingAsync(nameOrId);
        return resolved.IsSuccess ? resolved.Id : throw new CommandRefusedException(resolved.ErrorMessage);
    }

    private static string[] NamesIn(string[] args, string option) =>
        (CommandOptions.Value(args, option) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int? LimitIn(string[] args)
    {
        if (CommandOptions.Value(args, "--limit") is not { } typed) return null;
        return int.TryParse(typed, out var limit) && limit > 0
            ? limit
            : throw new CommandRefusedException("--limit is a whole number above 0.");
    }

    private static string[] WordsBeside(string[] args, params string[] options)
    {
        bool IsGiven(string word) => options.Any(option => option.EndsWith('=')
            ? word.StartsWith(option, StringComparison.OrdinalIgnoreCase)
            : word.Equals(option, StringComparison.OrdinalIgnoreCase));

        var words = args.Where(word => !IsGiven(word)).ToArray();
        return words.FirstOrDefault(word => word.StartsWith("--")) is { } unknown
            ? throw new CommandRefusedException($"This command does not take '{unknown}'. Its options: {string.Join(", ", options)}")
            : words;
    }

    private async Task HandleMutationsAsync(string[] args)
    {
        if (args.Length == 0)
        {
            await HandleModelMutationsAsync(args);
            return;
        }

        var mutationType = args[0].ToLowerInvariant();

        switch (mutationType)
        {
            case "model":
                await HandleModelMutationsAsync(args.Skip(1).ToArray());
                break;
            case "thing":
                await HandleThingMutationsAsync(args.Skip(1).ToArray());
                break;
            case "relationship" or "rel":
                await HandleRelationshipMutationsAsync(args.Skip(1).ToArray());
                break;
            default:
                await HandleImplicitThingMutationsAsync(args);
                break;
        }
    }

    private async Task HandleModelMutationsAsync(string[] args)
    {
        var timeRange = TimeArguments.Window(args, 0);
        var result = await _client.GetModelMutationsAsync(timeRange.Start, timeRange.End);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleThingMutationsAsync(string[] args)
    {
        if (args.Length < 1)
            throw new CommandRefusedException("Usage: temporal mutations thing <thing> [startTime] [endTime]");

        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException(resolveResult.ErrorMessage);

        var timeRange = TimeArguments.Window(args, 1);
        var result = await _client.GetThingMutationsAsync(resolveResult.Id, timeRange.Start, timeRange.End);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleRelationshipMutationsAsync(string[] args)
    {
        if (args.Length < 1)
            throw new CommandRefusedException("Usage: temporal mutations relationship <relationship-id> [startTime] [endTime]");

        if (!Guid.TryParse(args[0], out var relationshipId))
            throw new CommandRefusedException($"Invalid relationship ID: {args[0]}");

        var timeRange = TimeArguments.Window(args, 1);
        var result = await _client.GetRelationshipMutationsAsync(relationshipId, timeRange.Start, timeRange.End);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleImplicitThingMutationsAsync(string[] args)
    {
        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException($"""
                {resolveResult.ErrorMessage}

                Usage: temporal mutations [model|thing <name>|relationship <id>] [startTime] [endTime]
                  Omit type to show all model mutations
                """);

        var timeRange = TimeArguments.Window(args, 1);
        var result = await _client.GetThingMutationsAsync(resolveResult.Id, timeRange.Start, timeRange.End);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private static DateTime? ParseTimestampOrNow(string input) =>
        input.Equals("now", StringComparison.OrdinalIgnoreCase) ? null : TimeArguments.Instant(input);

    private const string Usage = """
        Temporal query commands:

          temporal snapshot [timestamp]
            Get a complete snapshot of the model at a point in time.
            Use 'now' or omit timestamp for current state.

          temporal history <thing> <property> [startTime] [endTime]
            Show change history for a property within a time range.
            --limit=N             Only the newest N values
            --by=hour|day|month|year --function=Average|Min|Max|Sum|Count
                                  One figure for each period, from startTime up to now

          temporal at <thing> <timestamp>
            Show the state of a thing at a specific time.
            --inherited           Also the values it took from its kinds
            --deleted             Also find a thing deleted since

          temporal changes <since> --things=a,b | --kind=<kind>
            Show what changed on several things after an instant.
            --within=<thing>      Only things of the kind inside this one
            --properties=a,b      Only these properties
            --predicates=a,b      Relationships made or withdrawn along these predicates
            --limit=N             Only the newest N changes
            Without --properties or --predicates, every property the kinds declare.

          temporal mutations [model|thing <name>|relationship <id>] [startTime] [endTime]
            Show all property mutations within a time range.
            - mutations             Show all mutations across the model
            - mutations model       Same as above
            - mutations <name>      Show mutations for a thing by name or ID
            - mutations thing <name>  Show mutations for a thing
            - mutations rel <id>    Show mutations for a relationship

        Note: <thing> can be a GUID or a unique name.
        Timestamps use ISO 8601 format: 2026-01-15T12:30:00Z
        """;
}
