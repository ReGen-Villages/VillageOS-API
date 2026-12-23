using System.Text.Json;

namespace vos.Service.ModelBridge.Services;

// One call whose answer another Thing already holds. Call is passed on as it came, so whoever planned it can match it.
// PropertiesCopiedWhole take no span, because a value answered beside the series is stored when it was fetched.
public sealed record PlannedCopy(
    JsonElement Call,
    Guid CopiedFrom,
    Guid CopiedTo,
    IReadOnlyList<string> Properties,
    AnswerRecord Answer,
    DateTime? From = null,
    DateTime? Until = null,
    string? WhereEqual = null,
    IReadOnlyList<string>? PropertiesCopiedWhole = null)
{
    public bool HasSpan => From is not null || Until is not null;
}

// The Thing recording what the earlier call came to, and the properties that hold when it was answered and why it failed.
public sealed record AnswerRecord(Guid ThingId, string AnsweredIn, string FailedIn);

public sealed record CopiedHistory(bool Copied, IReadOnlyList<CopiedSeries> Series);

public sealed record CopiedSeries(string Property, DateTime? NewestAt, JsonElement Newest);
