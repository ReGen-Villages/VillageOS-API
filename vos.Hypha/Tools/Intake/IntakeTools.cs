using vos.Service.Shared.Roles;

namespace vos.Hypha.Tools.Intake;

public sealed class IntakeTools
{
    public static readonly IReadOnlyDictionary<string, Role> Pages = new Dictionary<string, Role>
    {
        ["lite"] = LandIntakeRoles.SubmitterLiteDataPage,
        ["pro"] = LandIntakeRoles.SubmitterProDataPage,
    };
}
