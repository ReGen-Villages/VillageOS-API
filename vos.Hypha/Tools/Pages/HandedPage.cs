using System.Text.Json;

namespace vos.Hypha.Tools.Pages;

public sealed record HandedAnswer(string Method, string Path, string? Body, string Answer);

public sealed record RefusedRead(string Method, string Path, string? Body);

// The view reads these fields by name in vos.Trellis/src/pageView/handedPage.ts, which no compiler checks against this file.
public sealed record HandedPage(
    string PageId, IReadOnlyList<string?> ScopeIds, string Language, IReadOnlyList<JsonElement> Things, IReadOnlyList<JsonElement> Relationships,
    IReadOnlyList<HandedAnswer> Answers, IReadOnlyList<RefusedRead> Refused);
