using System.Globalization;
using vos.Service.Forage.Helpers;
using vos.Service.Forage.Services;

namespace vos.Service.Forage.Steps;

// One call answered from another Thing of the model, in the shape ModelBridge's copy mode takes.
public sealed record PlannedCopy(
    PlannedCall Call,
    Guid CopiedFrom,
    Guid CopiedTo,
    IReadOnlyList<string> Properties,
    IReadOnlyList<string> PropertiesCopiedWhole,
    AnswerToWaitFor Answer,
    DateTime? From,
    DateTime? Until,
    string? WhereEqual);

public sealed record AnswerToWaitFor(Guid ThingId, string AnsweredIn, string FailedIn);

// BeganAt is when its first record was made, and null where none of its calls is under way.
public sealed record EarlierSite(
    Guid Id,
    IReadOnlyList<CoveringSource> Covering,
    IReadOnlyList<RecordedCoverage> Recorded,
    IReadOnlyDictionary<string, string> Values,
    DateTime? BeganAt = null);

// Which of a new site's calls an earlier site of the model answers. Two sites under way are put in one order, by
// when they began and then by identifier, so they never wait for each other.
public sealed class PlannedCopies(
    Guid siteId, DateTime? beganAt, IReadOnlyDictionary<string, string> siteValues, IReadOnlyList<EarlierSite> earlierSites, DateTime now)
{
    // As long as the drawing lets a copy wait, so a site that stopped without saying why holds no later one longer.
    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(180);

    private sealed record EarlierAnswer(EarlierSite Site, RecordedCoverage Record, string? WhereEqual);

    public bool IsAnsweredAtTheSamePosition(PlannedCall call, CoveringSource source) =>
        AnswersTo(call, source).Any(answer => answer.Record.Resolved && answer.WhereEqual is null);

    // Null where the call has to be fetched.
    public PlannedCopy? CopyFor(PlannedCall call, CoveringSource source)
    {
        var chosen = AnswersTo(call, source)
            .Where(answer => answer.Record.Resolved || IsWaitedFor(answer))
            .OrderByDescending(answer => answer.Record.Resolved)
            .ThenByDescending(answer => answer.Record.Resolved && answer.WhereEqual is null)
            .ThenByDescending(answer => answer.Record.ResolvedAt)
            .ThenBy(answer => answer.Site.BeganAt)
            .ThenBy(answer => answer.Site.Id)
            .FirstOrDefault();
        if (chosen is null) return null;

        var isDated = WindowSlices.TryReadWindow(call.AddressParameters, out var start, out var end);
        var offset = OffsetReadingsAreStoredBy(chosen.Site);
        var properties = PropertiesOf(source, figure => !isDated || figure.AskedForByDate);
        if (properties.Count == 0) return null;

        return new PlannedCopy(
            call, chosen.Record.SubjectId, call.SubjectId, properties,
            isDated && (call.Slice?.Index ?? 0) == 0 ? PropertiesOf(source, figure => !figure.AskedForByDate) : [],
            new AnswerToWaitFor(chosen.Record.CoverageId, CoveringSourceResolver.ResolvedAtProperty, CoveringSourceResolver.FailureReasonProperty),
            isDated ? StartOf(start, offset!.Value) : null,
            isDated ? StartOf(end.AddDays(1), offset!.Value) : null,
            chosen.WhereEqual);
    }

    // Each set of values by which a site that is not read yet could answer the call better than those read do.
    public IEnumerable<IReadOnlyList<string>> StillLookedForBy(PlannedCall call, CoveringSource source)
    {
        var answered = AnswersTo(call, source).Where(answer => answer.Record.Resolved).ToList();
        if (answered.Any(answer => answer.WhereEqual is null)) yield break;

        yield return source.AskedWith;
        if (answered.Count == 0 && SharedYearsFor(call, source) is { } shared) yield return shared.EqualFirst;
    }

    private IEnumerable<EarlierAnswer> AnswersTo(PlannedCall call, CoveringSource source)
    {
        var isDated = WindowSlices.TryReadWindow(call.AddressParameters, out _, out _);
        foreach (var site in earlierSites)
            if ((!isDated || OffsetReadingsAreStoredBy(site) is not null)
                && WhereItAsked(site, call, source) is (var subjectId, var whereEqual)
                && site.Recorded.FirstOrDefault(record => record.SubjectId == subjectId && record.SourceId == source.SourceId) is { } record)
                yield return new EarlierAnswer(site, record, whereEqual);
    }

    private (Guid SubjectId, string? WhereEqual)? WhereItAsked(EarlierSite site, PlannedCall call, CoveringSource source)
    {
        var asked = site.Covering.FirstOrDefault(covering => covering.SourceId == source.SourceId)?.Calls ?? [];
        if (source.AskedWith.Count > 0
            && asked.FirstOrDefault(earlier => HoldTheSame(source.AskedWith, call.AddressParameters, earlier.Values)) is { } same)
            return (same.SubjectId, null);

        return SharedYearsFor(call, source) is { } shared && HoldTheSame(shared.EqualFirst, siteValues, site.Values)
            ? (site.Id, shared.ComparedBy)
            : null;
    }

    // Null where the call may not be answered from a compared year.
    private SharedYears? SharedYearsFor(PlannedCall call, CoveringSource source) =>
        call.SubjectId == siteId
        && source.SharedYears is { } shared
        && WindowSlices.TryReadWindow(call.AddressParameters, out var start, out _)
        && start.Year >= shared.FirstYear
        && shared.EqualFirst.All(siteValues.ContainsKey)
            ? shared
            : null;

    private bool IsWaitedFor(EarlierAnswer answer) =>
        !answer.Record.Failed
        && beganAt is { } own
        && answer.Site.BeganAt is { } theirs
        && now - theirs < LongestWait
        && (theirs, answer.Site.Id).CompareTo((own, siteId)) < 0;

    private int? OffsetReadingsAreStoredBy(EarlierSite site) =>
        int.TryParse(
            site.Values.GetValueOrDefault(CoveringSourceResolver.UtcOffsetProperty) ?? siteValues.GetValueOrDefault(CoveringSourceResolver.UtcOffsetProperty),
            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var seconds)
            ? seconds
            : null;

    private static DateTime StartOf(DateOnly day, int offsetSeconds) =>
        day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddSeconds(-offsetSeconds);

    private static List<string> PropertiesOf(CoveringSource source, Func<ProvidedFigure, bool> isTaken) =>
        [.. source.Provided.Where(isTaken).Select(figure => figure.Property)];

    private static bool HoldTheSame(
        IReadOnlyList<string> names, IReadOnlyDictionary<string, string> own, IReadOnlyDictionary<string, string> theirs) =>
        names.All(name => own.TryGetValue(name, out var value) && theirs.TryGetValue(name, out var other)
            && string.Equals(value, other, StringComparison.Ordinal));
}
