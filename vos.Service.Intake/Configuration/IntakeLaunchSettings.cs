using System.Globalization;
using vos.Service.Shared.Configuration;

namespace vos.Service.Intake.Configuration;

// The common service settings plus the origins the public form is served from. No origin given leaves
// the list empty, which is a service that allows no cross-origin caller at all.
public sealed record IntakeLaunchSettings(
    ServiceLaunchSettings Service, string[] PublicFormOrigins, string DocumentDirectory,
    string UnsentFileDirectory, int MostUnsentFileMegabytes, string? PathPrefix)
{
    public const string DefaultUnsentFileDirectory = "unsent-files";
    public const int DefaultMostUnsentFileMegabytes = 500;

    // Where the files a submitter shares are kept, keyed by submission, when no folder is
    // given: beside the service, so a deployment that never shares a file configures nothing.
    public const string DefaultDocumentDirectory = "documents";

    public static IntakeLaunchSettings? Parse(string[]? arguments, IConfiguration? configuration = null)
    {
        var reader = new LaunchSettingReader(arguments, configuration);

        var service = ServiceLaunchSettings.Parse(reader);
        if (service is null || ReadMostUnsentFileMegabytes(reader) is not { } mostUnsentFileMegabytes)
            return null;

        var pathPrefix = reader.Read("pathPrefix");
        if (pathPrefix is not null && !pathPrefix.StartsWith('/'))
            return null;

        return new IntakeLaunchSettings(
            service, ReadPublicFormOrigins(reader),
            ReadDirectory(reader, "documentDirectory", DefaultDocumentDirectory),
            ReadDirectory(reader, "unsentFileDirectory", DefaultUnsentFileDirectory),
            mostUnsentFileMegabytes, pathPrefix);
    }

    private static string[] ReadPublicFormOrigins(LaunchSettingReader reader) =>
        reader.Read("publicFormOrigin")
            ?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

    private static string ReadDirectory(LaunchSettingReader reader, string flagName, string whenNotGiven)
    {
        var raw = reader.Read(flagName);
        return string.IsNullOrWhiteSpace(raw) ? whenNotGiven : raw.Trim();
    }

    private static int? ReadMostUnsentFileMegabytes(LaunchSettingReader reader)
    {
        var raw = reader.Read("mostUnsentFileMegabytes");
        if (string.IsNullOrWhiteSpace(raw)) return DefaultMostUnsentFileMegabytes;
        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var megabytes) ? megabytes : null;
    }

    public static string UsageMessage => ServiceLaunchSettings.BuildUsageMessage(
        " [--publicFormOrigin=<origin>[,<origin>]] [--documentDirectory=<path>] [--unsentFileDirectory=<path>]"
        + " [--mostUnsentFileMegabytes=<number>] [--pathPrefix=<prefix>]" + MailDelivery.UsageSummary,
        "\n  --publicFormOrigin  Origin(s) of the public form allowed to call this service across origins"
        + "\n  --documentDirectory Folder the files submitters share are kept in, beside the service unless rooted"
        + "\n  --unsentFileDirectory Folder a file waits in until an assistant sends its submission, beside the service unless rooted"
        + $"\n  --mostUnsentFileMegabytes Most that folder holds in all, {DefaultMostUnsentFileMegabytes} unless given"
        + "\n  --pathPrefix Path prefix, beginning with a slash, a proxy in front leaves on each request, such as /intake, for one that cannot take it off"
        + MailDelivery.UsageMessage);
}
