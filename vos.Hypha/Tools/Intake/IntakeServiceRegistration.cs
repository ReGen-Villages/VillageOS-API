using Microsoft.Extensions.DependencyInjection;

namespace vos.Hypha.Tools.Intake;

public static class IntakeServiceRegistration
{
    public static IServiceCollection AddIntakeService(
        this IServiceCollection services, string? intakeUrl, string? publicFormUrl, HttpMessageHandler? transport = null) =>
        intakeUrl is null
            ? services
            : services.AddSingleton(new IntakeClient(intakeUrl, transport) { PublicFormUrl = publicFormUrl });
}
