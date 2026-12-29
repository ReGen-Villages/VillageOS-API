namespace vos.Taproot;

public class OutputOptions
{
    public bool ShowGuids { get; set; }

    public string FormatIdentifier(string name, string guid)
    {
        if (string.IsNullOrEmpty(name) || name == "N/A")
            return ShowGuids ? guid : name;

        return ShowGuids ? $"{name} ({guid})" : name;
    }

    public string FormatIdentifier(string name, Guid guid)
    {
        return FormatIdentifier(name, guid.ToString());
    }

    public static (OutputOptions Options, string RemainingArgs) ParseFromArgs(string args)
    {
        var (showGuids, rest) = CommandWords.TakeOption(args, "--showguids", "-g");
        return (new OutputOptions { ShowGuids = showGuids }, rest);
    }
}
