using vos.Service.Shared.Configuration;

namespace vos.Service.Forage.Configuration;

public sealed record ForageLaunchSettings(ServiceLaunchSettings Service)
{
    // How much of a source's window one planned call asks for. A year of hourly readings is a body of a
    // megabyte or so, reshaped in under a second and written as one set — the size a call was already
    // proven to carry. The reach itself is the model's to declare; how much of it one call takes is not.
    public const int SourceWindowDays = 365;

    public static ForageLaunchSettings? Parse(string[]? arguments, IConfiguration? configuration = null) =>
        ServiceLaunchSettings.Parse(new LaunchSettingReader(arguments, configuration)) is { } service
            ? new ForageLaunchSettings(service)
            : null;

    public static string UsageMessage => ServiceLaunchSettings.BuildUsageMessage();
}
