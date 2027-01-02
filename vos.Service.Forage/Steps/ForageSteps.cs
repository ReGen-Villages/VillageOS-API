using System.Text.Json;
using Microsoft.Extensions.Logging;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Services;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;

namespace vos.Service.Forage.Steps;

// Each stage of a discovery run as a pipeline step, chosen by the `step` its service holds in callParameters. A failed
// read of the model is answered as a failure that may be tried again, never as an empty answer.
public sealed class ForageSteps : DagNodeService
{
    public const string StepSetting = "step";

    public const string RelationshipCallRefusal =
        "Forage no longer runs a discovery on a relationship: discovery is the drawn pipeline, whose boxes call Forage's steps.";

    public const string ResolveRegion = "resolveRegion";
    public const string PlanComparisons = "planComparisons";
    public const string PlanCalls = "planCalls";
    public const string RecordResults = "recordResults";
    public const string ResolveWords = "resolveWords";
    public const string MarkDiscovered = "markDiscovered";
    public const string OfferSource = "offerSource";

    // An object beside the address values, which are text, so it never fills a source's address.
    private const string MissingDivisionField = "missingDivision";

    private sealed record StepKind(string Name, string Title, IReadOnlyList<PortDescriptor> Ports);

    private static readonly IReadOnlyList<StepKind> Kinds =
    [
        new(ResolveRegion, "resolve region", [PortDescriptor.Input("site", "object", required: true), PortDescriptor.Output("address", "object")]),
        new(PlanComparisons, "plan comparisons",
            [PortDescriptor.Input("site", "object", required: true), PortDescriptor.Input("address", "object"), PortDescriptor.Output("calls", "object")]),
        new(PlanCalls, "plan calls",
        [
            PortDescriptor.Input("site", "object", required: true), PortDescriptor.Input("address", "object"), PortDescriptor.Input("compared", "object"),
            PortDescriptor.Output("calls", "object"), PortDescriptor.Output("copies", "object"),
        ]),
        new(RecordResults, "record results",
        [
            PortDescriptor.Input("resolved", "object"), PortDescriptor.Input("unresolved", "object"),
            // Never read: wired from the box that has the subjects' histories judged, it keeps the results from being
            // recorded, and the site from being stamped, before every subject is judged.
            PortDescriptor.Input("judged", "object"),
            PortDescriptor.Output("resolved", "object"), PortDescriptor.Output("unresolved", "object"),
        ]),
        new(ResolveWords, "resolve words",
        [
            PortDescriptor.Input("resolved", "object", required: true), PortDescriptor.Input("site", "object"),
            PortDescriptor.Output("written", "object"), PortDescriptor.Output("unknownWords", "object"), PortDescriptor.Output("refusedWords", "object"),
        ]),
        new(MarkDiscovered, "mark discovered",
        [
            PortDescriptor.Input("site", "object"),
            // Never read: wired from Resolve words' success alone, it is what keeps the box from running, and the
            // site from being stamped, when Resolve words fails.
            PortDescriptor.Input("written", "object", required: true),
            PortDescriptor.Output("site", "object"), PortDescriptor.Output("study", "object"),
        ]),
        new(OfferSource, "offer a source", [PortDescriptor.Input("source", "object", required: true), PortDescriptor.Output("outstanding", "object")]),
    ];

    private readonly CoveringSourceService _coveringSources;
    private readonly CoverageLedger _ledger;
    private readonly DivisionResolver _divisions;
    private readonly SitePlacesWriter _sitePlaces;
    private readonly VocabularyEdgeWriter _vocabularyEdges;
    private readonly EarlierSiteSearch _earlierSites;
    private readonly CopiedRelationships _copiedRelationships;
    private readonly int _yearsPerSlice;

    public ForageSteps(
        IHttpClientFactory httpClientFactory,
        ILogger<ForageSteps> logger,
        string myceliumUrl,
        LaunchToken? launchToken,
        string? apiKey,
        CoveringSourceService coveringSources,
        CoverageLedger ledger,
        DivisionResolver divisions,
        SitePlacesWriter sitePlaces,
        VocabularyEdgeWriter vocabularyEdges,
        EarlierSiteSearch earlierSites,
        CopiedRelationships copiedRelationships,
        int yearsPerSlice)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey)
    {
        _coveringSources = coveringSources;
        _ledger = ledger;
        _divisions = divisions;
        _sitePlaces = sitePlaces;
        _vocabularyEdges = vocabularyEdges;
        _earlierSites = earlierSites;
        _copiedRelationships = copiedRelationships;
        _yearsPerSlice = yearsPerSlice;
    }

    // Every port any step declares. A box is declared from one step's manifest, which ManifestOf answers.
    public override IReadOnlyList<PortDescriptor> Ports { get; } = Kinds.SelectMany(kind => kind.Ports).Distinct().ToList();

    public static object? ManifestOf(string step) => Kinds.FirstOrDefault(kind => kind.Name == step) is { } kind
        ? new
        {
            service = $"Forage {kind.Title}",
            ports = kind.Ports,
        }
        : null;

    protected override Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken) =>
        (context.Param(StepSetting) is { ValueKind: JsonValueKind.String } step ? step.GetString() : null) switch
        {
            ResolveRegion => ResolveRegionAsync(context, cancellationToken),
            PlanComparisons => PlanComparisonsAsync(context, cancellationToken),
            PlanCalls => PlanCallsAsync(context, cancellationToken),
            RecordResults => RecordResultsAsync(context, cancellationToken),
            ResolveWords => ResolveWordsAsync(context, cancellationToken),
            MarkDiscovered => MarkDiscoveredAsync(context, cancellationToken),
            OfferSource => OfferSourceAsync(context, cancellationToken),
            _ => throw new InvalidOperationException(
                $"A Forage step service holds its step as '{StepSetting}' in its callParameters, one of: {string.Join(", ", Kinds.Select(kind => kind.Name))}."),
        };

    private async Task<NodeResult> ResolveRegionAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var siteId = ThingIdOn(context, "site");
        var coverage = await SiteCoverageAsync(siteId, cancellationToken);
        var region = await _divisions.RegionAsync(siteId, coverage, context.Deadline, cancellationToken);
        await _sitePlaces.RelateAsync(siteId, cancellationToken);
        var address = coverage.Address.ToDictionary(value => value.Key, value => (object)value.Value, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in region.Values) address[name] = value;
        if (region.Missing is { } missing) address[MissingDivisionField] = missing;
        return NodeResult.Ok(("address", (object?)Json(address)));
    }

    // The sources of the series another source's years are compared by, fetched before the rest is planned.
    private async Task<NodeResult> PlanComparisonsAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var siteId = ThingIdOn(context, "site");
        var coverage = await AddressedCoverageAsync(context, siteId, cancellationToken);
        var comparedBy = coverage.Covering.Select(source => source.SharedYears?.ComparedBy).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var comparisons = CoverageLedger.Unanswered(coverage)
            .Where(call => call.Source.SharedYears is null && call.Source.Provided.Any(figure => comparedBy.Contains(figure.Property)))
            .ToList();
        if (comparisons.Count == 0) return NodeResult.Ok(("calls", (object?)Json(comparisons)));

        var calls = Planned(comparisons).ToList();
        var copies = await _earlierSites.CopiesForAsync(siteId, coverage, comparisons, calls, coverage.Address, cancellationToken);
        return NodeResult.Ok(("calls", (object?)Json(
            calls.Where(planned => !copies.IsAnsweredAtTheSamePosition(planned.Call, planned.Source)).Select(planned => planned.Call))));
    }

    private async Task<NodeResult> PlanCallsAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var siteId = ThingIdOn(context, "site");
        var coverage = await AddressedCoverageAsync(context, siteId, cancellationToken);

        foreach (var source in coverage.Covering.Where(source => source.Calls.Count == 0))
            Logger.LogInformation("Source {Source} resolves onto Things site {SiteId} holds none of; nothing to fetch", source.Name, siteId);
        if (coverage.Vocabulary == null)
            Logger.LogError("The model declares no coverage archetype, so nothing is recorded about what site {SiteId}'s calls find, "
                + "and every call will be planned again", siteId);

        var compared = ListsOn(context, "compared").ToList();
        var fetched = compared.Select(PlannedCalls.CallOf).OfType<PlannedCall>().Select(call => (call.SubjectId, call.SourceId)).ToHashSet();
        var values = new Dictionary<string, string>(coverage.Address, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in PlannedCalls.ValuesWritten(compared)) values[name] = value;

        // The records are written before the other sites are read, so of two sites begun together the later one finds the first.
        var outstanding = await _ledger.OutstandingAsync(coverage, cancellationToken);
        var withoutADivision = outstanding.Where(call => LacksItsDivision(call, coverage.Lookup)).ToHashSet();
        var calls = Planned(outstanding.Where(call =>
            !withoutADivision.Contains(call) && !fetched.Contains((call.Call.SubjectId, call.Source.SourceId)))).ToList();
        var copies = await _earlierSites.CopiesForAsync(siteId, coverage, outstanding, calls, values, cancellationToken);
        var planned = calls.Select(item => (item.Call, Copy: copies.CopyFor(item.Call, item.Source))).ToList();

        // Last, so a step tried again after a failed read has not counted an attempt twice.
        await RecordWithoutADivisionAsync(withoutADivision, MissingDivisionOn(context), cancellationToken);
        return NodeResult.Ok(
            ("calls", (object?)Json(planned.Where(item => item.Copy is null).Select(item => item.Call))),
            ("copies", Json(planned.Select(item => item.Copy).OfType<PlannedCopy>())));
    }

    private static bool LacksItsDivision(OutstandingCall call, DivisionLookup? lookup) =>
        lookup is not null
        && call.Source.AskedWith.Contains(lookup.CodeProperty, StringComparer.OrdinalIgnoreCase)
        && !call.Call.Values.ContainsKey(lookup.CodeProperty);

    private static MissingDivision MissingDivisionOn(NodeContext context) =>
        context.Input("address") is { ValueKind: JsonValueKind.Object } address && address.TryGetProperty(MissingDivisionField, out var missing)
            ? missing.Deserialize<MissingDivision>(JsonSerializerOptions.Web)!
            : new MissingDivision("Resolve region handed on no reason.", IsSettled: false);

    private async Task RecordWithoutADivisionAsync(
        IReadOnlyCollection<OutstandingCall> calls, MissingDivision missing, CancellationToken cancellationToken)
    {
        foreach (var call in calls)
        {
            var reason = $"Not asked, because the site has no division. {missing.Reason}";
            await _ledger.RecordAsync(
                call, new SourceOutcome(call.Source.Name, missing.IsSettled, reason, call.Call.SubjectName, call.Call.SubjectId, SourceId: call.Source.SourceId),
                cancellationToken);
            Logger.LogWarning("Source {Source} was not asked about {Subject}: {Reason}", call.Source.Name, call.Call.SubjectName, reason);
        }
    }

    private IEnumerable<(PlannedCall Call, CoveringSource Source)> Planned(IEnumerable<OutstandingCall> outstanding) =>
        outstanding.SelectMany(call => PlannedCalls.From([call], _yearsPerSlice).Select(planned => (planned, call.Source)));

    private async Task<NodeResult> RecordResultsAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var outcomes = ListsOn(context, "resolved").Select(outcome => PlannedCalls.OutcomeOf(outcome, resolved: true))
            .Concat(ListsOn(context, "unresolved").Select(outcome => PlannedCalls.OutcomeOf(outcome, resolved: false)))
            .ToList();

        // Before the records, because a record marked answered is never planned again.
        await _copiedRelationships.WriteAsync(
            [
                .. outcomes.Where(outcome => outcome.CopiedFrom is not null)
                    .Select(outcome => new CopiedAnswer(outcome.Call.SourceId, outcome.CopiedFrom!.Value, outcome.Call.SubjectId))
                    .Distinct(),
            ],
            cancellationToken);

        var results = new List<CallResult>();
        foreach (var (call, result) in PlannedCalls.Fold(outcomes))
        {
            await _ledger.RecordAsync(
                new OutstandingCall(
                    new CoveringSource(call.SourceId, call.Source, call.EndpointName, []),
                    new SourceCall(call.SubjectId, call.Subject, call.AddressParameters),
                    call.RecordId, call.Attempts),
                new SourceOutcome(result.Source, result.Resolved, result.Reason, result.Subject, result.SubjectId, result.Written, result.SourceId,
                    AnsweredAt: result.AnsweredAt),
                cancellationToken);
            if (!result.Resolved)
                Logger.LogWarning("Source {Source} left {Subject} undiscovered: {Reason}", result.Source, result.Subject, result.Reason);
            results.Add(result);
        }

        return NodeResult.Ok(
            ("resolved", (object?)Json(results.Where(result => result.Resolved))),
            ("unresolved", Json(results.Where(result => !result.Resolved))));
    }

    private async Task<NodeResult> ResolveWordsAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var resolved = ListOn(context, "resolved")
            .Select(result => result.Deserialize<CallResult>(JsonSerializerOptions.Web)
                ?? throw new InvalidOperationException("Resolve words was handed a resolved call it cannot read."))
            .Select(result => new SourceOutcome(result.Source, true, null, result.Subject, result.SubjectId, result.Written, result.SourceId))
            .ToList();

        // A drawing need not wire it: then only the words of this run's calls are resolved.
        Guid? siteId = context.Input("site") is null or { ValueKind: JsonValueKind.Null } ? null : ThingIdOn(context, "site");
        var words = await _vocabularyEdges.ResolveAsync(new DiscoveryReport(resolved, []), cancellationToken, siteId)
            ?? throw new FailureCanBeTriedAgainException("Could not read the vocabulary declarations the fetched words resolve by.");

        var outputs = new Dictionary<string, object?>
        {
            ["written"] = Json(words.Written.Select(Relationship)),
            ["unknownWords"] = Json(words.Unknown),
            ["refusedWords"] = Json(words.Refused.Select(refused => new
            {
                subjectId = refused.Edge.SubjectId, subject = refused.Edge.SubjectName, word = refused.Edge.Word, reason = refused.Reason,
            })),
        };
        if (words.Faulted.Count > 0)
            throw new InvalidOperationException(
                "The platform rejected the relationships for: "
                + string.Join("; ", words.Faulted.Select(faulted => $"'{faulted.Edge.Word}' on {faulted.Edge.SubjectName}: {faulted.Reason}")) + ".");
        if (words.NotWritten.Count > 0)
            throw new FailureCanBeTriedAgainException(
                "Could not write the relationships for: " + string.Join(", ", words.NotWritten.Select(edge => $"'{edge.Word}' on {edge.SubjectName}")) + ".",
                outputs: outputs);
        return NodeResult.Ok(outputs);
    }

    // The study is read before the stamp, so a site with no one study is left awaiting rather than marked discovered.
    private async Task<NodeResult> MarkDiscoveredAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var siteId = ThingIdOn(context, "site");
        var study = (await SiteCoverageAsync(siteId, cancellationToken)).Studies switch
        {
            [var only] => only,
            [] => throw new InvalidOperationException($"Site {siteId} has no study that studies it."),
            var several => throw new InvalidOperationException(
                $"Site {siteId} has {several.Count} studies that study it, so which one its analyses read is not clear."),
        };
        if (!await _ledger.StampWorkedOutAsync(siteId, cancellationToken))
            throw new FailureCanBeTriedAgainException($"Could not stamp site {siteId} as worked out.");

        return NodeResult.Ok(new Dictionary<string, object?>
        {
            ["site"] = context.Input("site"),
            ["study"] = Json(new { id = study.Id, name = study.Name }),
        });
    }

    private async Task<NodeResult> OfferSourceAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var sourceId = ThingIdOn(context, "source");
        var coverage = await _coveringSources.ForSourceAsync(sourceId, cancellationToken)
            ?? throw new FailureCanBeTriedAgainException($"Could not read which sites source {sourceId} reaches.");
        if (coverage.Vocabulary == null)
            throw new InvalidOperationException(
                $"The model declares no coverage archetype, so source {sourceId} cannot be offered to the sites it covers.");

        var outstanding = await _ledger.OutstandingAsync(coverage, cancellationToken);
        if (outstanding.Where(call => call.CoverageId is null).ToList() is { Count: > 0 } unrecorded)
            throw new FailureCanBeTriedAgainException(
                $"Could not record source {unrecorded[0].Source.Name} as outstanding for: {string.Join(", ", unrecorded.Select(call => call.Call.SubjectName))}.");
        if (!await _ledger.StampWorkedOutAsync(sourceId, cancellationToken))
            throw new FailureCanBeTriedAgainException($"Could not stamp source {sourceId} as offered.");

        return NodeResult.Ok(("outstanding", (object?)Json(outstanding.Select(call => new
        {
            subjectId = call.Call.SubjectId,
            subject = call.Call.SubjectName,
            sourceId = call.Source.SourceId,
            source = call.Source.Name,
            recordId = call.CoverageId,
        }))));
    }

    // With the values Resolve region answered, which the model may not show yet.
    private async Task<SiteCoverage> AddressedCoverageAsync(NodeContext context, Guid siteId, CancellationToken cancellationToken)
    {
        var coverage = await SiteCoverageAsync(siteId, cancellationToken);
        if (TextValues(context.Input("address")) is not { } address) return coverage;

        var values = new Dictionary<string, string>(address, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in coverage.Address) values[name] = value;
        return coverage with { Covering = CoveringSourceResolver.AlsoAddressedWith(coverage.Covering, address), Address = values };
    }

    private async Task<SiteCoverage> SiteCoverageAsync(Guid siteId, CancellationToken cancellationToken) =>
        await _coveringSources.ForSiteAsync(siteId, cancellationToken)
        ?? throw new FailureCanBeTriedAgainException($"Could not read which sources cover site {siteId}.");

    private static object Relationship(PlannedVocabularyEdge edge) => new
    {
        subjectId = edge.SubjectId,
        subject = edge.SubjectName,
        word = edge.Word,
        memberId = edge.MemberId,
    };

    // A Thing reaches a port as its id, or as the object a run's subject is, naming it by "id".
    private static Guid ThingIdOn(NodeContext context, string port)
    {
        var value = context.Input(port);
        var id = value is { ValueKind: JsonValueKind.Object } thing && thing.TryGetProperty("id", out var named) ? named : value;
        return id is { ValueKind: JsonValueKind.String } text && text.TryGetGuid(out var thingId)
            ? thingId
            : throw new InvalidOperationException($"A Forage step takes the {port} on its '{port}' input as a Thing: its id, or an object naming it by \"id\".");
    }

    // Several boxes wired into one input each fill a field of it with their own list.
    private static IEnumerable<JsonElement> ListsOn(NodeContext context, string port) =>
        context.Input(port) is { ValueKind: JsonValueKind.Object } boxes
            ? boxes.EnumerateObject().SelectMany(box => ListIn(box.Value, port)).ToList()
            : ListOn(context, port);

    private static IEnumerable<JsonElement> ListOn(NodeContext context, string port) => ListIn(context.Input(port), port);

    // Absent and null are an empty list: a fail wire that carried nothing still settles the port.
    private static IEnumerable<JsonElement> ListIn(JsonElement? value, string port) => value switch
    {
        { ValueKind: JsonValueKind.Array } list => list.EnumerateArray().Where(item => item.ValueKind != JsonValueKind.Null).ToList(),
        null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => [],
        _ => throw new InvalidOperationException($"A Forage step takes a list on its '{port}' input."),
    };

    private static IReadOnlyDictionary<string, string>? TextValues(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Object } values
            ? values.EnumerateObject()
                .Where(entry => entry.Value.ValueKind == JsonValueKind.String)
                .ToDictionary(entry => entry.Name, entry => entry.Value.GetString()!, StringComparer.OrdinalIgnoreCase)
            : null;

    private static JsonElement Json<T>(T value) => JsonSerializer.SerializeToElement(value, JsonSerializerOptions.Web);
}
