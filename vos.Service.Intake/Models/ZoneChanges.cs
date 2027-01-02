namespace vos.Service.Intake.Models;

public sealed record ZoneAsked(string? SubmissionId, string? EmailAddress, ZoneChange? Zone);

public sealed record SiteZoneAsked(ZoneChange? Zone);

// Corners draw a new zone; an identifier changes or removes that zone. What is left out stays as it is, UsesNotAllowed replaces the
// whole list, and an empty source withdraws the one that stands.
public sealed record ZoneChange(
    Guid? Id, IReadOnlyList<BoundaryPoint?>? Corners, IReadOnlyList<Guid>? UsesNotAllowed, IReadOnlyList<ZoneLimitChange?>? Limits, string? Source,
    bool Remove = false);

// Without a figure the limit is withdrawn.
public sealed record ZoneLimitChange(Guid Limit, double? Figure, string? Source);
