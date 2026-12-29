using static vos.PlatformClient.ModelReading;

namespace vos.Taproot;

// `pipeline list`, `pipeline run`, `pipeline cancel` and `pipeline history`. Which Thing is a pipeline
// or a run is read from the role Thing binding its archetype, the same contract the orchestrator reads, so a
// model may call those archetypes whatever suits it.
public class PipelineCommandHandler : CommandHandlerWithOutputOptions
{
    public static readonly Guid PipelineRoleId = new("f8bc9986-6eef-54d9-9940-4aca2497109b");
    public static readonly Guid PipelineRunRoleId = new("b682b68f-0101-5ab4-a7a9-13c3e43df873");
    private static readonly Guid RunOfRoleId = new("ac3bb71f-b074-554a-a694-4b89dc0cd9e9");

    // The orchestrator is reached as the endpoint service at this subdomain, as Trellis reaches it.
    public const string OrchestratorSubdomain = "phloem";

    // Names the request-log entry a run started from; the platform's own word, not a model's.
    private const string RequestIdProperty = "requestId";

    // A run is stopped by a stop request related to it along the orchestrator's own connection; both are found
    // through the role Things binding them, whose identifiers are the standard version 5 identifiers of their words.
    public static readonly Guid StopRequestRoleId = new("159ef90f-8089-5055-b5a9-8839d5e28e7a");
    public static readonly Guid RunStoppingRoleId = new("7acbab6c-58f3-5145-a9c0-18a907197131");

    public PipelineCommandHandler(string arg, TextWriter writer, MyceliumClient mycelium)
        : base(arg, writer, mycelium)
    {
    }

    public async Task ExecuteAsync()
    {
        await Subcommands.RunAsync(_arg, new Dictionary<string, Func<string[], Task>>(StringComparer.OrdinalIgnoreCase)
        {
            ["list"] = _ => ListAsync(),
            ["history"] = HistoryAsync,
        }, Usage, new Dictionary<string, Func<string, Task>>(StringComparer.OrdinalIgnoreCase)
        {
            ["run"] = RunAsync,
            ["cancel"] = CancelAsync,
        });
    }

    private async Task ListAsync()
    {
        var model = await ModelSnapshot.ReadAsync(_mycelium);
        if (BoundBy(model, PipelineRoleId) is not { } archetype)
            throw new CommandRefusedException("This model binds no archetype to the pipeline role.");

        var pipelines = await _mycelium.GetThingsAsync(new ThingListNarrowing(Type: NameOf(model, archetype)));
        if (pipelines.GetArrayLength() == 0)
        {
            _writer.WriteLine("No pipelines.");
            return;
        }

        _writer.WriteLine($"Pipelines ({pipelines.GetArrayLength()}):");
        foreach (var pipeline in pipelines.EnumerateArray())
            _writer.WriteLine($"  {_options.FormatIdentifier(pipeline.GetStringOrDefault("Name"), pipeline.GetStringOrDefault("Id"))}");
    }

    private async Task RunAsync(string typed)
    {
        var (words, rest) = CommandWords.Leading(typed, 1);
        if (words is not [var pipeline])
            throw new CommandRefusedException("Usage: pipeline run <pipeline> [json parameters] [--wait]");

        var resolved = await _resolver.ResolveThingAsync(pipeline);
        if (!resolved.IsSuccess)
            throw new CommandRefusedException(resolved.ErrorMessage);

        var (wait, parameters) = CommandWords.TakeOption(rest, "--wait");
        if (parameters.Length == 0) parameters = "{}";
        if (!CommandParser.IsJson(parameters))
            throw new CommandRefusedException("the parameters are not JSON. Nothing was sent.");

        var body = $"{{\"pipelineId\":\"{resolved.Id}\",\"parameters\":{parameters},\"async\":{(wait ? "false" : "true")}}}";
        CommandParser.WriteJsonOrText(_writer, await _mycelium.PostToEndpointAsync(OrchestratorSubdomain, body));
    }

    private async Task CancelAsync(string typed)
    {
        var (words, reason) = CommandWords.Leading(typed, 1);
        if (words is not [var run] || !Guid.TryParse(run, out var runId))
            throw new CommandRefusedException("Usage: pipeline cancel <run-id> [reason]");

        var model = await ModelSnapshot.ReadAsync(_mycelium);
        var isPredicate = OneNamed(model, IsPredicateName);
        var kind = BoundBy(model, StopRequestRoleId);
        var stops = BoundBy(model, RunStoppingRoleId);
        if (isPredicate is null || kind is null || stops is null)
            throw new CommandRefusedException("this model binds nothing to stopping a run, so no stop request was written.");

        if (reason.Length == 0) reason = "Cancelled from Taproot.";
        var request = Identifier(await _mycelium.CreateThingAsync("Stop request", false), "Id");
        await _mycelium.CreateRelationshipAsync(request, isPredicate.Value, kind.Value);
        await _mycelium.SetPropertyAsync(request, "reason", "string", reason);
        await _mycelium.CreateRelationshipAsync(request, stops.Value, runId);
        _writer.WriteLine($"Stop requested for run {runId}.");
    }

    private async Task HistoryAsync(string[] args)
    {
        if (args.Length == 0)
            throw new CommandRefusedException("Usage: pipeline history <pipeline>");

        var resolved = await _resolver.ResolveThingAsync(args[0]);
        if (!resolved.IsSuccess)
            throw new CommandRefusedException(resolved.ErrorMessage);

        var model = await ModelSnapshot.ReadAsync(_mycelium);
        if (BoundBy(model, PipelineRunRoleId) is not { } runArchetype)
            throw new CommandRefusedException("This model binds no archetype to the pipeline run role.");
        if (BoundBy(model, RunOfRoleId) is not { } runOf)
            throw new CommandRefusedException("This model binds no predicate to the runOf role.");

        var ofThisPipeline = EdgesThrough(model, runOf)
            .Where(edge => Target(edge) == resolved.Id)
            .Select(Subject)
            .ToHashSet();
        var runs = (await _mycelium.GetThingsAsync(new ThingListNarrowing(Type: NameOf(model, runArchetype))))
            .EnumerateArray()
            .Select(run => Identifier(run, "Id"))
            .Where(ofThisPipeline.Contains)
            .Select(id => (
                Id: id,
                Started: Value(model, id, "startedUtc") ?? "",
                Status: Value(model, id, "status") ?? "",
                Request: Value(model, id, RequestIdProperty)))
            .OrderByDescending(run => run.Started, StringComparer.Ordinal)
            .ToList();

        var pipelineName = await _resolver.ResolveNameAsync(resolved.Id);
        if (runs.Count == 0)
        {
            _writer.WriteLine($"No runs of {_options.FormatIdentifier(pipelineName, resolved.Id)}.");
            return;
        }

        _writer.WriteLine($"Runs of {_options.FormatIdentifier(pipelineName, resolved.Id)}, newest first:");
        foreach (var run in runs)
            _writer.WriteLine($"  {run.Started,-28} {run.Status,-10} {run.Id}{(run.Request is null ? "" : $"  request {run.Request}")}");
    }

    private const string Usage = """
        Usage: pipeline list [--showguids]               - Every pipeline the model holds
               pipeline run <pipeline> [json parameters] [--wait]
                                                         - Start a run; --wait prints the per-node result instead of the run id
               pipeline cancel <run-id> [reason]         - Ask a running, waiting or trying pipeline to stop
               pipeline history <pipeline>               - The runs of a pipeline, newest first

        <pipeline> can be a GUID or a unique name. Pipelines and runs are found through the role
        Things the model binds their archetypes to, never by an archetype's name.
        """;
}
