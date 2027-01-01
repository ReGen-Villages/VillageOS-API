using ModelContextProtocol;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Generic;

public static class PastInstant
{
    public const string ExpectedForm =
        "as a date such as 2026-01-15 or an instant such as 2026-01-15T12:30:00Z. Without an offset it is read as Coordinated Universal Time.";

    public static (DateTime? From, DateTime? To) Window(string? from, string? to)
    {
        var window = (From: Read(from, "from"), To: Read(to, "to"));
        return window.To < window.From ? throw new McpException("The window ends before it begins.") : window;
    }

    public static DateTime? Read(string? text, string parameter) =>
        text is null ? null
        : Timestamps.TryParse(text, out var instant)
            ? Timestamps.InUniversalTime(instant)
            : throw new McpException($"{parameter} cannot be read: {QuotedText.Of(text)}. Write it {ExpectedForm}");
}
