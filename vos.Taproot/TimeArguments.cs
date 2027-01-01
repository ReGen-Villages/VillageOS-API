namespace vos.Taproot;

internal static class TimeArguments
{
    public static DateTime Instant(string text) =>
        Timestamps.TryParse(text, out var instant)
            ? instant
            : throw new CommandRefusedException($"Invalid timestamp: {text}{Environment.NewLine}{Timestamps.ExpectedForm}");

    public static (DateTime? Start, DateTime? End) Window(string[] arguments, int startIndex) =>
        (At(arguments, startIndex), At(arguments, startIndex + 1));

    private static DateTime? At(string[] arguments, int index) =>
        index < arguments.Length ? Instant(arguments[index]) : null;
}
