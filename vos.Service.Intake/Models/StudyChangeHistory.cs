using System.Text.Json;

namespace vos.Service.Intake.Models;

public sealed record StudyHistoryAsked(string? SubmissionId, string? EmailAddress);

// The engine's own answer: one value that changed, or one relationship made or withdrawn.
public sealed record ModelChanges(bool More, IReadOnlyList<ModelChange> Changes);

public sealed record ModelChange(
    DateTime At, Guid ThingId, string ThingName, string? Property, JsonElement? Before, JsonElement? After, RelationshipChanged? Relationship);

public sealed record RelationshipChanged(Guid PredicateId, Guid TargetId, string TargetName, bool Withdrawn);

public sealed record StudyChangeHistory(bool More, IReadOnlyList<StudyChangeStep> Steps);

// What was written together. ChangedBy is null where the submitter made the changes.
public sealed record StudyChangeStep(DateTime At, IReadOnlyDictionary<string, string>? ChangedBy, IReadOnlyList<StudyInputChange> Changes);

// Before and After are a value, or the Thing chosen. Null where the study stated neither, so the model's own held.
public sealed record StudyInputChange(Guid ThingId, string ThingName, Guid InputId, object? Before, object? After)
{
    // By page language, because a page is sent only the names of the inputs it shows itself.
    public IReadOnlyDictionary<string, string>? InputWording { get; init; }
}

public sealed record ChosenThing(Guid Id, string Name);
