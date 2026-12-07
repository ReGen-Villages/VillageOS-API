using System.Text.Json;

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
        if (args.Length < 2)
            throw new CommandRefusedException("Usage: temporal history <thing> <property-name> [startTime] [endTime]");

        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException(resolveResult.ErrorMessage);

        var timeRange = ParseTimeRange(args, 2);
        var result = await _client.GetPropertyVersionsAsync(resolveResult.Id, args[1], timeRange.Start, timeRange.End);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleAtAsync(string[] args)
    {
        if (args.Length < 2)
            throw new CommandRefusedException("Usage: temporal at <thing> <timestamp>");

        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException(resolveResult.ErrorMessage);

        var timestamp = ParseTimestampOrNow(args[1]);
        var result = await _client.GetThingAtTimeAsync(resolveResult.Id, timestamp)
            ?? throw new CommandRefusedException($"Thing not found: {resolveResult.Id}");
        CommandParser.WriteFormattedJson(_writer, result);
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
        var timeRange = ParseTimeRange(args, 0);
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

        var timeRange = ParseTimeRange(args, 1);
        var result = await _client.GetThingMutationsAsync(resolveResult.Id, timeRange.Start, timeRange.End);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleRelationshipMutationsAsync(string[] args)
    {
        if (args.Length < 1)
            throw new CommandRefusedException("Usage: temporal mutations relationship <relationship-id> [startTime] [endTime]");

        if (!Guid.TryParse(args[0], out var relationshipId))
            throw new CommandRefusedException($"Invalid relationship ID: {args[0]}");

        var timeRange = ParseTimeRange(args, 1);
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

        var timeRange = ParseTimeRange(args, 1);
        var result = await _client.GetThingMutationsAsync(resolveResult.Id, timeRange.Start, timeRange.End);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private static DateTime? ParseTimestampOrNow(string input)
    {
        if (input.Equals("now", StringComparison.OrdinalIgnoreCase))
            return null;

        if (Timestamps.TryParse(input, out var parsed))
            return parsed;

        throw new CommandRefusedException($"Invalid timestamp: {input}{Environment.NewLine}{Timestamps.ExpectedForm}");
    }

    private TimeRange ParseTimeRange(string[] args, int startIndex)
    {
        DateTime? start = null;
        DateTime? end = null;

        if (args.Length > startIndex && Timestamps.TryParse(args[startIndex], out var st))
            start = st;
        if (args.Length > startIndex + 1 && Timestamps.TryParse(args[startIndex + 1], out var et))
            end = et;

        return new TimeRange(start, end);
    }

    private const string Usage = """
        Temporal query commands:

          temporal snapshot [timestamp]
            Get a complete snapshot of the model at a point in time.
            Use 'now' or omit timestamp for current state.

          temporal history <thing> <property> [startTime] [endTime]
            Show change history for a property within a time range.

          temporal at <thing> <timestamp>
            Show the state of a thing at a specific time.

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

    private readonly struct TimeRange
    {
        public DateTime? Start { get; }
        public DateTime? End { get; }

        public TimeRange(DateTime? start, DateTime? end)
        {
            Start = start;
            End = end;
        }
    }
}
