using Microsoft.Extensions.DependencyInjection;

namespace vos.Hypha.Tools.Intake;

public static class IntakeServiceRegistration
{
    public static IServiceCollection AddIntakeService(
        this IServiceCollection services, string? intakeUrl, string? publicFormUrl, HttpMessageHandler? transport = null) =>
        services;
}
