using System.Net;
using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;

namespace vos.Service.ModelBridge.Services;

internal static class SaveRefusal
{
    private static readonly HashSet<string> TypesThatAskForANewCalculation = new(StringComparer.Ordinal)
    {
        "/problems/fragment/relied-on-has-changed",
        "/problems/fragment/part-too-old",
    };

    // Told apart by the problem's type, because the platform answers 409 for other refusals too.
    public static string KindOf(HttpStatusCode status, string body) =>
        RegistrationAnswer.MaySucceedLater(status) ? FailureKinds.NotReached
        : TypeIn(body) is { } type && TypesThatAskForANewCalculation.Contains(type) ? FailureKinds.SomethingChanged
        : status is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized ? FailureKinds.NoRight
        : FailureKinds.RefusedByARule;

    private static string? TypeIn(string body)
    {
        try
        {
            using var problem = JsonDocument.Parse(body);
            return problem.RootElement is { ValueKind: JsonValueKind.Object } members
                   && members.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
                ? type.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
