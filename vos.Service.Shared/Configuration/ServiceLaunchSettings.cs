using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace vos.Service.Shared.Configuration;

// A limit left null means the platform did not say, so the service may set any limit of its own or none.
public record ServiceLaunchSettings(
    int Port,
    string MyceliumUrl,
    string? Token = null,
    string? VerificationKey = null,
    string? Issuer = null,
    string? Audience = null,
    string? ApiKey = null,
    string? LogDirectory = null,
    TimeSpan? ServiceCallLimit = null,
    TimeSpan? PassedOnRequestLimit = null,
    bool LogToFile = true,
    TimeSpan? RegistrationCheck = null,
    string? UnusableRegistrationCheck = null)
{
    public const int LowestPort = 1;
    public const int HighestPort = 65535;

    public static readonly TimeSpan DefaultRegistrationCheck = TimeSpan.FromSeconds(60);

    public TimeSpan RegistrationCheckEvery => RegistrationCheck ?? DefaultRegistrationCheck;

    // The broker's own default, for a service started by hand with no limit given.
    public static readonly TimeSpan PassedOnRequestLimitWhenNoneIsGiven = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan WaitBeyondThePassedOnRequestLimit = TimeSpan.FromSeconds(5);

    // Longer than the broker's limit, so the broker, which holds the number, always gives up first.
    public TimeSpan WaitForAPassedOnRequest =>
        (PassedOnRequestLimit ?? PassedOnRequestLimitWhenNoneIsGiven) + WaitBeyondThePassedOnRequestLimit;

    public static ServiceLaunchSettings? Parse(string[]? arguments, IConfiguration? configuration = null) =>
        Parse(new LaunchSettingReader(arguments, configuration));

    // Null is the caller's signal to print the usage message and stop.
    public static ServiceLaunchSettings? Parse(LaunchSettingReader reader)
    {
        var myceliumUrl = reader.Read("myceliumUrl");
        if (string.IsNullOrEmpty(myceliumUrl))
            return null;

        if (!TryReadPort(reader, out var port))
            return null;

        // A service runs on one credential, because a token and a key act as different callers with different reach.
        var token = reader.ReadCredential("token");
        var apiKey = reader.ReadCredential("apiKey");
        if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(apiKey))
            return null;

        var registrationCheck = ReadLimit(reader, "registrationCheckSeconds");
        return new ServiceLaunchSettings(
            port,
            myceliumUrl,
            token,
            reader.ReadCredential("verificationKey"),
            reader.Read("issuer"),
            reader.Read("audience"),
            apiKey,
            reader.Read("logDirectory"),
            ReadLimit(reader, "serviceCallLimitSeconds"),
            ReadLimit(reader, "passedOnRequestLimitSeconds"),
            LogToFile: reader.Read("logToFile") != "false",
            RegistrationCheck: registrationCheck,
            UnusableRegistrationCheck: registrationCheck is null ? reader.Read("registrationCheckSeconds") : null);
    }

    // An unusable value is read as no limit, the way every other optional setting falls back.
    private static TimeSpan? ReadLimit(LaunchSettingReader reader, string flagName) =>
        int.TryParse(reader.Read(flagName), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
        && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : null;

    private static bool TryReadPort(LaunchSettingReader reader, out int port)
    {
        port = 0;
        var raw = reader.Read("port");
        return raw is not null
            && int.TryParse(raw, out port)
            && port is >= LowestPort and <= HighestPort;
    }

    private const string CommonFlagSummary =
        "--port=<port> --myceliumUrl=<url> [--issuer=<issuer>] [--audience=<audience>] [--logDirectory=<folder>]" +
        " [--serviceCallLimitSeconds=<n>] [--passedOnRequestLimitSeconds=<n>] [--registrationCheckSeconds=<n>] [--logToFile=false]";

    private const string CommonFlagDescriptions =
        "  --port          Port number for the service to listen on\n" +
        "  --myceliumUrl   URL of the VOS Mycelium\n" +
        "  --issuer        JWT issuer Mycelium signs with; required by every service that asks its callers for a token\n" +
        "  --audience      This service's own recipient name, which an inbound token must name; required likewise\n" +
        "  --logDirectory  Folder the service writes its log file to (default: logs, four folders above the build)\n" +
        "  --serviceCallLimitSeconds      How long Mycelium waits for this service to answer a service call\n" +
        "  --passedOnRequestLimitSeconds  How long Mycelium waits for an answer to a request it passes on\n" +
        "  --registrationCheckSeconds     How often the service checks Mycelium still holds its registration (default: 60)\n" +
        "  --logToFile     false writes no log file, only standard output, for a service whose output is captured";

    private const string CredentialDescriptions =
        "\n\nSupplied through configuration or the environment, never the command line:\n" +
        "  Token            Service JWT for authenticating with Mycelium (optional)\n" +
        "  ApiKey           API key exchanged for short-lived tokens, for a service that outlives any JWT (optional)\n" +
        "                   Give Token or ApiKey, not both: the service refuses to start with the two together\n" +
        "  VerificationKey  Base64 of Mycelium's public signing key, for checking inbound requests; a service that asks its callers for a token refuses to start without it";

    public static string UsageMessage => BuildUsageMessage();

    // A service with settings of its own passes them here rather than writing its own usage message,
    // so every service names the standard flags the same way.
    public static string BuildUsageMessage(
        string extraFlagSummary = "",
        string extraFlagDescriptions = "") =>
        $"Usage: dotnet run -- {CommonFlagSummary}{extraFlagSummary}\n" +
        $"{CommonFlagDescriptions}{extraFlagDescriptions}{CredentialDescriptions}";
}
