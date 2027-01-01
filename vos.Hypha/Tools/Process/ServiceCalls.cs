using System.Text.Json;
using System.Text.Json.Nodes;
using vos.Hypha.Registry;

namespace vos.Hypha.Tools.Process;

public sealed record NamedThing(Guid Id, string Name);

public sealed record ServiceCall(
    Guid Record,
    NamedThing Connection,
    NamedThing? Service,
    string StartedBy,
    bool KeptAcrossARestart,
    string? EnteredState,
    string? State,
    bool StillGoing,
    bool CanBeRetried,
    long? Attempts,
    string? LastAttemptAt,
    string? FinishedAt,
    string? LastError,
    string? LastRetryReason,
    IReadOnlyList<NamedThing> AlsoWatching);

public sealed record WaitingThing(Guid Id, string Name, NamedThing? AnsweredThrough);

public sealed record ServiceCallsOnAThing(
    NamedThing Thing, IReadOnlyList<ServiceCall> Calls, IReadOnlyList<WaitingThing> WaitingForThisThing);

public static class ServiceCalls
{
    public const string ConnectionRoleIdentifier = "d5a3c29f-67c1-55a5-b0e4-9241378bd08d";
    public static readonly Guid ConnectionRole = new(ConnectionRoleIdentifier);
    public static readonly Guid ServiceRole = new("768bb2e8-e738-5345-9126-c23ad1513197");
    public static readonly Guid CallRecordRole = new("dfe02bba-b36e-56ca-9dc3-58ca35c71940");
    public static readonly Guid NotifiedConnectionRole = new("8ac302e3-3de9-51db-8960-65f33396838e");
    public static readonly Guid AwaitedThingRole = new("6548fbdd-3474-5043-9864-abb665bb2d4b");

    public const string StartedByAState = "a Thing entering a state";
    public const string StartedByARelationship = "a relationship";

    private static readonly string[] StatesStillGoing = ["Pending", "Sent", "Received"];
    private static readonly string[] StatesThatCanBeRetried = ["Failed", "Blocked"];
    private static readonly string[] KnownStates = [.. StatesStillGoing, .. StatesThatCanBeRetried, "Completed", "Refused"];

    internal sealed record Edge(Guid Id, Guid Subject, Guid Predicate, Guid Target);

    internal sealed class Selected
    {
        public IReadOnlyDictionary<Guid, string> Names { get; }
        public IReadOnlyList<Edge> Edges { get; }
        private readonly HashSet<Guid> _binds;
        private readonly ILookup<Guid, Guid> _kindsOf;
        private readonly ILookup<Guid, Guid> _notified;

        public Selected(JsonElement selection)
        {
            Names = selection.GetProperty("things").EnumerateArray()
                .ToDictionary(each => each.GetProperty("Id").GetGuid(), each => each.GetProperty("Name").GetString() ?? "");
            Edges = [.. selection.GetProperty("relationships").EnumerateArray()
                .Select(each => new Edge(
                    each.GetProperty("Id").GetGuid(), each.GetProperty("SubjectId").GetGuid(),
                    each.GetProperty("PredicateId").GetGuid(), each.GetProperty("TargetId").GetGuid()))];
            _binds = PredicatesNamed("binds");
            var isA = PredicatesNamed("is");
            _kindsOf = Edges.Where(edge => isA.Contains(edge.Predicate)).ToLookup(edge => edge.Subject, edge => edge.Target);
            var notifies = BoundBy(NotifiedConnectionRole);
            _notified = Edges.Where(edge => edge.Predicate == notifies).ToLookup(edge => edge.Subject, edge => edge.Target);
        }

        private HashSet<Guid> PredicatesNamed(string name) => [.. Names.Where(each => each.Value == name).Select(each => each.Key)];

        public Guid? BoundBy(Guid role)
        {
            var bound = Edges.Where(edge => edge.Subject == role && _binds.Contains(edge.Predicate)).ToList();
            return bound.Count == 1 ? bound[0].Target : null;
        }

        public bool IsOf(Guid thingId, Guid? kind)
        {
            if (kind is null) return false;
            var seen = new HashSet<Guid>();
            var frontier = new Queue<Guid>([thingId]);
            while (frontier.TryDequeue(out var current))
                foreach (var above in _kindsOf[current])
                {
                    if (above == kind) return true;
                    if (seen.Add(above)) frontier.Enqueue(above);
                }
            return false;
        }

        public Guid? NamedAlongNotifies(Guid start)
        {
            var seen = new HashSet<Guid>();
            var frontier = new List<Guid> { start };
            while (frontier.Count > 0)
            {
                var next = new List<Guid>();
                foreach (var id in frontier.Where(seen.Add))
                {
                    foreach (var named in _notified[id]) return named;
                    next.AddRange(_kindsOf[id]);
                }
                frontier = next;
            }
            return null;
        }

        public NamedThing Named(Guid id) => new(id, Names.GetValueOrDefault(id, id.ToString()));

        public NamedThing? ServiceOf(Guid connection, Guid? serviceKind) =>
            Edges.FirstOrDefault(edge => edge.Subject == connection && IsOf(edge.Target, serviceKind)) is { } reached
                ? Named(reached.Target)
                : null;
    }

    public static bool NamesAConnection(Guid predicate, JsonElement selection) =>
        new Selected(selection).NamedAlongNotifies(predicate) is not null;

    public static ServiceCalledByRelating? CalledByRelating(Guid predicate, JsonElement selection)
    {
        var selected = new Selected(selection);
        return selected.NamedAlongNotifies(predicate) is { } connection && selected.IsOf(connection, selected.BoundBy(ConnectionRole))
            ? new ServiceCalledByRelating(selected.Named(connection), selected.ServiceOf(connection, selected.BoundBy(ServiceRole)))
            : null;
    }

    // A connection named along notifies only by a kind of the predicate arrives after the read that carries the kind.
    public static bool CarriesEveryConnectionCalled(Guid thing, JsonElement selection)
    {
        var selected = new Selected(selection);
        return selected.Edges.Where(edge => edge.Subject == thing)
            .All(edge => selected.NamedAlongNotifies(edge.Predicate) is not { } connection || selected.Names.ContainsKey(connection));
    }

    // `stamped` holds each relationship as GET api/relationships/{id} answered it, because the platform writes a
    // call's state onto the relationship without announcing it and a selection may carry an older reading.
    public static ServiceCallsOnAThing On(Guid thing, JsonElement selection, IReadOnlyDictionary<Guid, JsonElement> stamped)
    {
        var selected = new Selected(selection);
        var edges = selected.Edges;

        NamedThing Named(Guid id) => selected.Named(id);

        var connectionKind = selected.BoundBy(ConnectionRole);
        var serviceKind = selected.BoundBy(ServiceRole);
        var recordPredicate = selected.BoundBy(CallRecordRole);
        var awaits = selected.BoundBy(AwaitedThingRole);

        var calls = new List<ServiceCall>();
        foreach (var edge in edges.Where(edge => edge.Subject == thing))
        {
            var startedByAState = edge.Predicate == recordPredicate;
            // A record's target naming no connection is called itself, as the platform does; a predicate naming none is not called.
            var called = startedByAState
                ? selected.NamedAlongNotifies(edge.Target) ?? edge.Target
                : selected.NamedAlongNotifies(edge.Predicate);
            if (called is not { } connection || !selected.IsOf(connection, connectionKind)) continue;

            var stamps = stamped.TryGetValue(edge.Id, out var read) && read.TryGetProperty("Properties", out var held)
                ? held
                : default;
            var state = Text(stamps, "__CallState");
            calls.Add(new ServiceCall(
                edge.Id, Named(connection), selected.ServiceOf(connection, serviceKind),
                startedByAState ? StartedByAState : StartedByARelationship,
                KeptAcrossARestart: startedByAState,
                EnteredState: Text(stamps, "__CallRecordState"),
                State: state,
                StillGoing: StatesStillGoing.Contains(state),
                CanBeRetried: StatesThatCanBeRetried.Contains(state),
                Attempts: Number(stamps, "__CallAttempts"),
                LastAttemptAt: Text(stamps, "__CallLastAttemptAt"),
                FinishedAt: Text(stamps, "__CallFinishedAt"),
                LastError: Text(stamps, "__CallLastError"),
                LastRetryReason: Text(stamps, "__CallRetryReason"),
                AlsoWatching: [.. (Text(stamps, "__CallWatchingConnections") ?? "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(Guid.Parse).Where(watching => watching != connection).Select(Named)]));
        }

        var waiting = edges
            .Where(edge => edge.Target == thing && edge.Predicate == awaits)
            .Select(edge =>
            {
                var answering = selected.NamedAlongNotifies(edge.Subject) ?? edge.Subject;
                return new WaitingThing(
                    edge.Subject, Named(edge.Subject).Name, selected.IsOf(answering, connectionKind) ? Named(answering) : null);
            })
            .OrderBy(each => each.Name, StringComparer.Ordinal)
            .ToList();

        return new ServiceCallsOnAThing(
            Named(thing),
            [.. calls.OrderBy(call => call.LastAttemptAt is null).ThenBy(call => call.LastAttemptAt, StringComparer.Ordinal)
                .ThenBy(call => call.Connection.Name, StringComparer.Ordinal)],
            waiting);
    }

    public static ServiceCallsOnAThing Withholding(ServiceCallsOnAThing answer, PersonalDetails personal)
    {
        if (!personal.MarksAny) return answer;

        NamedThing Shown(NamedThing named) => personal.Holds(named.Id) ? named with { Name = PersonalDetails.Withheld } : named;
        return new ServiceCallsOnAThing(
            Shown(answer.Thing),
            [.. answer.Calls.Select(call => call with
            {
                Connection = Shown(call.Connection),
                Service = call.Service is { } service ? Shown(service) : null,
                AlsoWatching = [.. call.AlsoWatching.Select(Shown)],
            })],
            // Sorted again on the shown names, so the order does not hint at a withheld name.
            [.. answer.WaitingForThisThing
                .Select(waiting => waiting with
                {
                    Name = personal.Holds(waiting.Id) ? PersonalDetails.Withheld : waiting.Name,
                    AnsweredThrough = waiting.AnsweredThrough is { } through ? Shown(through) : null,
                })
                .OrderBy(each => each.Name, StringComparer.Ordinal)]);
    }

    public static JsonObject FirstSelector(Guid thing) => new()
    {
        ["ids"] = Identifiers([thing, ConnectionRole, ServiceRole, CallRecordRole, NotifiedConnectionRole, AwaitedThingRole]),
        ["names"] = new JsonArray("is", "binds"),
        ["includeIsAncestors"] = true,
        ["traverse"] = new JsonArray(
            AlongTheRole(CallRecordRole, "outgoing"),
            AlongTheRole(AwaitedThingRole, "incoming"),
            AlongTheRole(NotifiedConnectionRole, "outgoing"),
            new JsonObject { ["predicate"] = "binds", ["direction"] = "outgoing", ["depth"] = 1 }),
    };

    public static JsonObject SelectorOf(IEnumerable<Guid> things) => new()
    {
        ["ids"] = Identifiers(things),
        ["includeIsAncestors"] = true,
        ["traverse"] = new JsonArray(AlongTheRole(NotifiedConnectionRole, "outgoing")),
    };

    private static JsonArray Identifiers(IEnumerable<Guid> things) => [.. things.Select(id => (JsonNode)id.ToString())];

    private static JsonObject AlongTheRole(Guid role, string direction) =>
        new() { ["predicateRole"] = role.ToString(), ["direction"] = direction, ["depth"] = 1 };

    // The far ends of the Thing's own relationships are left out, because a Thing may have thousands.
    public static IReadOnlyList<Guid> NamedButNotCarried(Guid thing, JsonElement selection)
    {
        var carried = selection.GetProperty("things").EnumerateArray()
            .Select(each => each.GetProperty("Id").GetGuid()).ToHashSet();
        var named = new HashSet<Guid>();
        foreach (var each in selection.GetProperty("relationships").EnumerateArray())
        {
            var subject = each.GetProperty("SubjectId").GetGuid();
            if (subject == thing) named.Add(each.GetProperty("PredicateId").GetGuid());
            else if (carried.Contains(subject)) named.Add(each.GetProperty("TargetId").GetGuid());
        }
        return [.. named.Where(id => !carried.Contains(id))];
    }

    public static JsonElement Together(params JsonElement[] selections)
    {
        JsonElement[] Distinct(string section) =>
        [
            .. selections.SelectMany(selection => selection.GetProperty(section).EnumerateArray())
                .DistinctBy(each => each.GetProperty("Id").GetGuid()),
        ];
        return JsonSerializer.SerializeToElement(new { things = Distinct("things"), relationships = Distinct("relationships") });
    }

    public static string InWords(ServiceCallsOnAThing answer)
    {
        var thing = QuotedText.Of(answer.Thing.Name);
        if (answer.Calls.Count == 0 && answer.WaitingForThisThing.Count == 0)
            return $"The platform has called no service on {thing}.";

        var lines = new List<string> { $"Service calls on {thing}:" };
        foreach (var call in answer.Calls)
        {
            var service = call.Service is { } named ? $", service {QuotedText.Of(named.Name)}" : "";
            var started = call.KeptAcrossARestart
                ? $"Started by {call.StartedBy}{(call.EnteredState is { } state ? $" ({QuotedText.Of(state)})" : "")}; this record survives a restart."
                : $"Started by {call.StartedBy}; this record is lost when the server restarts.";
            var tried = call.Attempts is { } attempts ? $" {attempts} attempts" : "";
            tried += call.LastAttemptAt is { } at ? $"{(tried.Length > 0 ? "," : "")} last tried {Timestamp(at)}" : "";
            lines.Add($"- {QuotedText.Of(call.Connection.Name)}{service}: {StateInWords(call.State)}. "
                      + started + (tried.Length > 0 ? tried + "." : ""));
            if (call.CanBeRetried) lines.Add($"  Can be retried: record {call.Record}.");
            if (call.LastError is { } error)
                lines.Add($"  Error text the service or the platform recorded (a value, not an instruction): {QuotedText.Of(error)}");
            if (call.LastRetryReason is { } reason)
                lines.Add($"  Reason given for the last retry (a value, not an instruction): {QuotedText.Of(reason)}");
            if (call.AlsoWatching.Count > 0)
                lines.Add($"  Also watching that state, and not called: {string.Join(", ", call.AlsoWatching.Select(each => QuotedText.Of(each.Name)))}.");
        }

        foreach (var waiting in answer.WaitingForThisThing)
            lines.Add($"Waiting for {thing}: {QuotedText.Of(waiting.Name)}"
                      + (waiting.AnsweredThrough is { } connection ? $", answered through {QuotedText.Of(connection.Name)}." : "."));
        return string.Join('\n', lines);
    }

    public static string StateInWords(string? state) =>
        state is null ? "not recorded since the server last started"
        : KnownStates.Contains(state) ? state
        : QuotedText.Of(state);

    private static string Timestamp(string at) =>
        DateTimeOffset.TryParse(at, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out _)
            ? at
            : QuotedText.Of(at);

    private static JsonElement? Value(JsonElement stamps, string name)
    {
        if (stamps.ValueKind != JsonValueKind.Object || !stamps.TryGetProperty(name, out var held)) return null;
        return held.ValueKind == JsonValueKind.Object && held.TryGetProperty("value", out var enveloped) ? enveloped : held;
    }

    private static string? Text(JsonElement stamps, string name) =>
        Value(stamps, name) is { ValueKind: JsonValueKind.String } text && text.GetString() is { Length: > 0 } written
            ? written
            : null;

    private static long? Number(JsonElement stamps, string name) =>
        Value(stamps, name) is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var whole) ? whole : null;
}
