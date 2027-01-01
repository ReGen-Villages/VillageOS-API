namespace vos.Service.Phloem.Model;

// The fixed model vocabulary the orchestrator reads: the built-in predicate binds (`is` is PlatformPredicates.Is),
// property names, and the port-direction values. These are the platform's own words, the same ones
// Mycelium spells out for itself. Which Thing plays which role, and which predicate a pipeline's parts and a run's
// records are joined along, is not among them — that is read from the role Thing that binds it, in PipelineRoles.
public static class ModelNames
{
    // A role Thing reaches the Thing playing it along this.
    public const string Binds = "binds";

    public const string Subdomain = "Subdomain";
    public const string Direction = "direction";
    public const string PortType = "type";
    public const string PortName = "portName";
    public const string Required = "required";
    // Field-level mapping on a wire: extract from-path of the upstream output, place at to-path of the
    // downstream input; empty = the whole payload. Several wires into one input deep-merge by their to-paths.
    public const string FromPath = "fromPath";
    public const string ToPath = "toPath";
    // JSONata on a wire, both optional: the item one runs on each item before the list one sees them all.
    public const string ItemTransform = "itemTransform";
    public const string ListTransform = "listTransform";
    public const string ParameterBindings = "parameterBindings";
    // On a service, a JSON object sent with every call any box makes to it, and which no box may set again.
    public const string CallParameters = "callParameters";
    public const string Collection = "collection";
    public const string EachItemOnce = "eachItemOnce";
    // An out port whose answers are Things: the node run is related to each.
    public const string Produces = "produces";
    public const string OnItemError = "onItemError";
    public const string ItemsAtOnce = "itemsAtOnce";
    public const string RunsAtOnce = "runsAtOnce";
    // On a queued run: queued runs begin lowest first, and a number given after a restart is above those given before it.
    public const string QueueNumber = "queueNumber";
    // The pipeline's published result — the Output boundary node's collected inputs, stored on the PipelineRun.
    public const string Result = "result";
    // The run's record: its parameters as given, and when it and each node run started and finished. A
    // node run also keeps its outputs, which a resumed run reads back, and its attempts.
    public const string Parameters = "parameters";
    public const string Status = "status";
    // A fan-out's node run for one item carries its index and how many items there were.
    public const string Index = "index";
    public const string Total = "total";
    public const string StartedUtc = "startedUtc";
    public const string FinishedUtc = "finishedUtc";
    // On a stop relationship, the instant the orchestrator had ended every run the stop named.
    public const string AnsweredUtc = "answeredUtc";
    // On a node that waits, the most model minutes it waits; on its node run, the model instant the wait fails at.
    public const string WaitsAtMostMinutes = "waitsAtMostMinutes";
    // On a node that waits for work done outside the model, the most real minutes it waits, whatever the model clock's speed.
    public const string WaitsAtMostRealMinutes = "waitsAtMostRealMinutes";
    public const string WaitsUntil = "waitsUntil";
    public const string WaitsUntilRealTime = "waitsUntilRealTime";
    // On the platform's answer to a waiting node run, the error of the call that failed for good.
    public const string CallFailedWith = "__CallFailedWith";
    public const string Outputs = "outputs";
    public const string StartedRun = "startedRun";
    // On a node, how many attempts its policy allows; on a node run, how many were made, or how often a step that
    // proposes and has no policy was asked. An attempt carries its number.
    public const string Attempts = "attempts";
    public const string Number = "number";
    public const string PauseMinutes = "pauseMinutes";
    public const string PauseSeconds = "pauseSeconds";
    public const string PauseGrowth = "pauseGrowth";
    public const string PauseSpread = "pauseSpread";
    public const string TryingMinutes = "tryingMinutes";
    // A pipeline the model starts is published; any other is a draft, run only as a rehearsal. A service that
    // rehearses writes nothing but its answer, so a rehearsal may call it; a run and the envelope say rehearsal.
    public const string Published = "published";
    public const string Rehearses = "rehearses";
    // A service that answers a repeated call for the same run, node and item with its first answer, so a call a restart
    // caught before it answered may be made again.
    public const string MayBeCalledAgain = "mayBeCalledAgain";
    // A service that writes nothing itself and answers what it proposes to write, so it may always calculate again.
    public const string ProposesWrites = "proposesWrites";
    public const string SavesProposals = "savesProposals";
    // The out port that carries what a service proposes to write, as the platform signed it.
    public const string Proposal = "proposal";
    public const string Rehearsal = "rehearsal";
    // On a stop request: the sentence a person wrote, which each run it stops records as its error.
    public const string Reason = "reason";
    // A stop node's ports: the Things whose runs it stops and the reason in, how many requests it wrote out.
    public const string Things = "things";
    public const string Requested = "requested";
    public const string Thing = "thing";
    public const string Reached = "reached";
    public const string Written = "written";
    // On a cadence: the model minutes between its runs, and the instant the last run it started was due. A run a
    // cadence starts carries that instant as its parameter `due`.
    public const string IntervalMinutes = "intervalMinutes";
    public const string LastDue = "lastDue";
    public const string Due = "due";
    // The broker's request-log entry that started a run. A plain identifier: what it names is outside the model.
    public const string RequestId = "requestId";
    // Held as an identifier because a call record is a relationship, and a relationship cannot be the target of another.
    public const string CallRecordId = "callRecordId";
    public const string Payload = "payload";
    public const string Error = "error";
    public const string Decision = "decision";
    public const string When = "when";

    public const string DirectionIn = "in";
    public const string DirectionOut = "out";

    // onItemError values: fail-fast (default) vs collect-partial.
    public const string OnItemErrorFail = "fail";
    public const string OnItemErrorContinue = "continue";

    public const string ResultSuccess = "success";
    public const string ResultFail = "fail";
}
