using System.Text.Json;

namespace vos.Service.Intake.Models;

public sealed record StudyChangesAsked(string? SubmissionId, string? EmailAddress, IReadOnlyList<StudyChange?>? Changes);

// Input is the Thing the model marks as adjustable: a property name, given a value, or a predicate, given the
// Thing chosen along it.
public sealed record StudyChange(Guid? ThingId, Guid? InputId, JsonElement? Value, Guid? ChosenId);

// Index is the change's place in the request, so a page shows each refusal beside its own field.
public sealed record RefusedChange(int Index, string Code, string Error, IReadOnlyDictionary<string, object?>? Values = null);
