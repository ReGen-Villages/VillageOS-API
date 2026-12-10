namespace vos.PlatformClient;

public class ConsoleOptions
{
    private static readonly string[] MyceliumUrlPrefixes = { "--mycelium-url=", "--mycelium=" };

    public string MyceliumUrl { get; set; } = "https://localhost:7243";
    public string? ApiKey { get; set; }

    // The API key is read only from the file VOS_API_KEY_FILE names: an argument list is readable by every process on
    // the host, the shell keeps it in its history file, and an environment value passes to every child process.
    // Every other setting is taken from the command line first, then the environment, then the default.
    public static ConsoleOptions Parse(string[] args)
    {
        var options = new ConsoleOptions();
        ApplyEnvironmentVariables(options);
        ApplyCommandLineArgs(options, args);
        return options;
    }

    private static void ApplyEnvironmentVariables(ConsoleOptions options)
    {
        var envUrl = Environment.GetEnvironmentVariable("VOS_MYCELIUM_URL");
        if (!string.IsNullOrWhiteSpace(envUrl))
            options.MyceliumUrl = envUrl;

        var keyFile = Environment.GetEnvironmentVariable("VOS_API_KEY_FILE");
        if (string.IsNullOrWhiteSpace(keyFile))
            return;
        if (!File.Exists(keyFile))
            throw new InvalidOperationException($"VOS_API_KEY_FILE names {keyFile}, and no file is there.");
        var key = File.ReadAllText(keyFile).Trim();
        if (key.Length > 0)
            options.ApiKey = key;
    }

    private static void ApplyCommandLineArgs(ConsoleOptions options, string[] args)
    {
        foreach (var arg in args)
        {
            if (TryExtractMyceliumUrl(arg, out var url))
                options.MyceliumUrl = url;
        }
    }

    private static bool TryExtractMyceliumUrl(string arg, out string value)
    {
        foreach (var prefix in MyceliumUrlPrefixes)
        {
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                value = arg.Substring(prefix.Length);
                return true;
            }
        }
        value = string.Empty;
        return false;
    }
}
