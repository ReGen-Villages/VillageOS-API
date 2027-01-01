using System.Globalization;

namespace vos.PlatformClient;

public static class Timestamps
{
    public const string ExpectedForm = "Use ISO 8601 format (e.g., 2026-01-15 or 2026-01-15T12:30:00Z) or 'now'";

    // No other form is taken, because 03/04/2026 is a day in March to one reader and in April to another.
    private static readonly string[] Forms =
        ["yyyy-MM-dd", "yyyy-MM-ddTHH:mmK", "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mm:ss.FFFFFFFK"];

    public static bool TryParse(string input, out DateTime result) =>
        DateTime.TryParseExact(input, Forms, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out result);

    public static DateTime InUniversalTime(DateTime instant) =>
        instant.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(instant, DateTimeKind.Utc) : instant.ToUniversalTime();
}
