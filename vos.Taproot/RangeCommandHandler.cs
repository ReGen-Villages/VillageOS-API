using System.Text.Json;

namespace vos.Taproot;

public class RangeCommandHandler
{
    private readonly TextWriter _writer;
    private readonly string _arg;
    private readonly MyceliumClient _client;
    private readonly NameResolver _resolver;
    private readonly Dictionary<string, Func<string[], Task>> _commandHandlers;

    public RangeCommandHandler(string arg, TextWriter writer, MyceliumClient client)
    {
        _writer = writer;
        _arg = arg;
        _client = client;
        _resolver = new NameResolver(client);
        _commandHandlers = BuildCommandHandlers();
    }

    private Dictionary<string, Func<string[], Task>> BuildCommandHandlers() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["create"] = HandleCreateAsync,
        ["add"] = HandleCreateAsync,
        ["list"] = HandleListAsync,
        ["get"] = HandleGetAsync,
        ["delete"] = HandleDeleteAsync,
        ["remove"] = HandleDeleteAsync
    };

    public async Task ExecuteAsync()
    {
        await Subcommands.RunAsync(_arg, _commandHandlers, Usage, new Dictionary<string, Func<string, Task>>(StringComparer.OrdinalIgnoreCase)
        {
            ["validate"] = HandleValidateAsync,
        });
    }

    private async Task HandleCreateAsync(string[] args)
    {
        if (args.Length < 3)
            throw new CommandRefusedException(CreateUsage);

        var (name, criteria, typedAfterTheCondition) = (args[1], args[2], args[3..]);
        RefuseWhatIsNotAnOption(typedAfterTheCondition);

        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException(resolveResult.ErrorMessage);

        if (typedAfterTheCondition.Length > 0)
        {
            await WriteWhatItWouldChangeAsync(resolveResult.Id, name, criteria);
            return;
        }

        CommandParser.WriteFormattedJson(_writer, await _client.CreateRangeAsync(resolveResult.Id, name, criteria));
    }

    private static void RefuseWhatIsNotAnOption(string[] typedAfterTheCondition)
    {
        var unknown = typedAfterTheCondition.FirstOrDefault(
            word => !word.Equals(PreviewOption, StringComparison.OrdinalIgnoreCase));
        if (unknown is null) return;

        throw new CommandRefusedException(LimitOptions.Contains(unknown, StringComparer.OrdinalIgnoreCase)
            ? $"'{unknown}' is not an option of range create. Write the limits in the condition: \"temp >= 20 AND temp <= 80\". Nothing was sent."
            : $"'{unknown}' is not an option of range create. A condition with spaces stands in quotation marks. Nothing was sent.");
    }

    private async Task WriteWhatItWouldChangeAsync(Guid id, string name, string criteria)
    {
        WriteValidationResult(await _client.ValidateCriteriaAsync(criteria));
        var thing = await _client.GetThingAsync(id) ?? throw new CommandRefusedException($"Thing not found: {id}");
        var ranges = await _client.GetRangesAsync(id);
        var held = ConditionHeld.Own(ranges, name) ?? ConditionHeld.Inherited(ranges, name);
        var trial = await RangeTrial.OfAsync(
            _client, new TriedThing(id, thing.GetProperty("Name").GetString() ?? ""), thing.IsTrue("IsArchetype"),
            name, held?.Criteria, criteria);

        _writer.WriteLine($"Now: {held?.Criteria ?? "no such range"}{(held?.InheritedFrom is { } kind ? $" (from {kind})" : "")}");
        _writer.WriteLine($"Tried on {trial.Tried} of {trial.OfThings} Things.");
        _writer.WriteLine($"Would enter '{name}': {NamesOf(trial.WouldEnter)}");
        _writer.WriteLine($"Would leave '{name}': {NamesOf(trial.WouldLeave)}");
        _writer.WriteLine("Nothing was written.");
    }

    private static string NamesOf(IReadOnlyList<TriedThing> things) =>
        things.Count == 0 ? "none" : string.Join(", ", things.Select(thing => thing.Name));

    private async Task HandleListAsync(string[] args)
    {
        if (args.Length < 1)
            throw new CommandRefusedException("""
                Usage: range list <thing>
                   or: range list relationship <id>
                """);

        if (args[0].Equals("relationship", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length < 2 || !Guid.TryParse(args[1], out var relationshipId))
                throw new CommandRefusedException("Usage: range list relationship <id>");

            CommandParser.WriteFormattedJson(_writer, await _client.GetRelationshipRangesAsync(relationshipId));
            return;
        }

        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException(resolveResult.ErrorMessage);

        var result = await _client.GetRangesAsync(resolveResult.Id);
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleGetAsync(string[] args)
    {
        if (args.Length < 2)
            throw new CommandRefusedException("Usage: range get <thing> <range-name>");

        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException(resolveResult.ErrorMessage);

        var result = await _client.GetRangeAsync(resolveResult.Id, args[1])
            ?? throw new CommandRefusedException($"Range not found: {args[1]}");
        CommandParser.WriteFormattedJson(_writer, result);
    }

    private async Task HandleDeleteAsync(string[] args)
    {
        if (args.Length < 2)
            throw new CommandRefusedException("Usage: range delete <thing> <range-name>");

        var resolveResult = await _resolver.ResolveThingAsync(args[0]);
        if (!resolveResult.IsSuccess)
            throw new CommandRefusedException(resolveResult.ErrorMessage);

        if (!await _client.DeleteRangeAsync(resolveResult.Id, args[1]))
            throw new CommandRefusedException($"Range not found: {args[1]}");

        _writer.WriteLine($"Deleted range '{args[1]}'");
    }

    private async Task HandleValidateAsync(string typed)
    {
        var criteria = CommandWords.WithoutMarksAround(typed);
        if (criteria.Length == 0)
            throw new CommandRefusedException(ValidateUsage);

        var result = await _client.ValidateCriteriaAsync(criteria);
        WriteValidationResult(result);
    }

    private void WriteValidationResult(JsonElement result)
    {
        if (result.TryGetProperty("isValid", out var isValid) && isValid.GetBoolean())
            _writer.WriteLine("Criteria is valid.");
        else if (result.TryGetProperty("error", out var error))
            throw new CommandRefusedException($"Invalid criteria: {error.GetString()}");
    }

    private const string PreviewOption = "--preview";

    private static readonly string[] LimitOptions = ["--property", "--bounds-min", "--bounds-max"];

    private const string CreateUsage = """
        Usage: range create <thing> <name> <criteria> [options]

        Options:
          --preview            Show which Things would enter or leave the state, and write nothing

        Examples:
          range create Sensor1 overheating "temp > 100"
          range create Sensor1 nominal "temp >= 20 AND temp <= 80"
        """;

    private const string ValidateUsage = """
        Usage: range validate <criteria>

        Example: range validate "temp > 100 AND rpm < 5000"
        """;

    private const string Usage = """
        Expected range commands:

          range create <thing> <name> <criteria> [options]
            Create an expected range on a thing.
            Options:
              --preview            Show which Things would enter or leave the state, and write nothing

          range list <thing>
            List all ranges for a thing.

          range list relationship <id>
            List the ranges a relationship carries of its own.

          range get <thing> <name>
            Get a specific range by name.

          range delete <thing> <name>
            Delete a range from a thing.

          range validate <criteria>
            Validate criteria syntax without creating a range.

        Criteria DSL Examples:
          "temp > 100"                     Simple comparison
          "temp > 100 AND rpm < 5000"      Compound expression
          "status IN ('active', 'pending')" Membership test
          "[connected_to.Sensor].temp > 50" Related thing reference

        Note: <thing> can be a GUID or a unique name.
        """;
}
