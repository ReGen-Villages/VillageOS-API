using System.Text.Json;

namespace vos.Service.Intake.Models;

public sealed record StudyChangesAsked(string? SubmissionId, string? EmailAddress, IReadOnlyList<StudyChange?>? Changes);

public sealed record SiteChangesAsked(IReadOnlyList<StudyChange?>? Changes);

public sealed record LayoutAsked(string? SubmissionId, string? EmailAddress);

public sealed record EntranceAsked(string? SubmissionId, string? EmailAddress, EntranceChange? Entrance);

public sealed record SiteEntranceAsked(EntranceChange? Entrance);

// Without a number a new entrance is marked, with one the entrance of that number is moved, switched or removed.
public sealed record EntranceChange(int? Number, double? Latitude, double? Longitude, bool Remove = false, bool? MobilityHub = null);

public sealed record MarkedEntrance(int Number, double Latitude, double Longitude, bool MobilityHub);

// Input is the Thing the model marks as adjustable: a property name, given a value or having its stated value
// withdrawn, or a predicate, given the Thing chosen along it.
public sealed record StudyChange(Guid? ThingId, Guid? InputId, JsonElement? Value, Guid? ChosenId, bool Withdraw = false);

public sealed record StatedValue(Guid Thing, string Property);

// Index is the change's place in the request, so a page shows each refusal beside its own field.
public sealed record RefusedChange(int Index, string Code, string Error, IReadOnlyDictionary<string, object?>? Values = null);
