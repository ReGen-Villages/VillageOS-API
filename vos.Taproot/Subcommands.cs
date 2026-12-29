namespace vos.Taproot;

internal static class Subcommands
{
    // A subcommand in `asTyped` is given the rest of the line and not its words, because it takes JSON or free text.
    public static Task RunAsync(
        string arg, IReadOnlyDictionary<string, Func<string[], Task>> table, string usage,
        IReadOnlyDictionary<string, Func<string, Task>>? asTyped = null)
    {
        var (words, rest) = CommandWords.Leading(arg, 1);
        if (words is [var subcommand])
        {
            if (asTyped is not null && asTyped.TryGetValue(subcommand, out var runAsTyped))
                return runAsTyped(rest);
            if (table.TryGetValue(subcommand, out var run))
                return run(CommandWords.Split(rest));
        }

        throw new CommandRefusedException(usage);
    }
}
