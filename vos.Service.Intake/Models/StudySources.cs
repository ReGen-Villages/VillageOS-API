using System.Text.Json;

namespace vos.Service.Intake.Models;

public sealed record StudySourcesAsked(string? SubmissionId, string? EmailAddress, string? Language);

public sealed record StudySources(IReadOnlyList<AssumptionGroup> Groups, IReadOnlyList<ListedDataRequest> DataRequests);

public sealed record AssumptionGroup(string Title, IReadOnlyList<ListedAssumption> Assumptions);

// WorkingNote and the title of a publication stay as they were written, so neither is in the page's language.
public sealed record ListedAssumption(
    string Name, IReadOnlyList<AssumedValue> Values, string? Unit, string? Status, bool IsUnsourced, string? Explanation,
    string? WorkingNote, IReadOnlyList<ListedReference> RestsOn);

// Of names the Thing the value is stated on, and only where several state one. Value is null where nothing states it.
public sealed record AssumedValue(string? Of, JsonElement? Value);

public sealed record ListedReference(string Title, string? Address);

public sealed record ListedDataRequest(string Name, string State, string? TermsAddress);
