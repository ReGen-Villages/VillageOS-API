using System.Text.Json;
using vos.PlatformClient;

namespace vos.Hypha.Registry;

public static class AssistantSettings
{
    // The version 5 identifier of the word assistantSettings, so every model declares the same role Thing.
    public static readonly Guid Role = new("65f0df0c-c5bb-5c77-97e4-6d8b511fa211");

    public const string MostWalkSteps = "mostWalkSteps";

    public const int MostWalkStepsWhereTheModelStatesNone = 99;

    public static async Task<int> MostWalkStepsAsync(MyceliumClient mycelium)
    {
        if (await mycelium.GetThingBoundByAsync(Role) is not { } settings)
            return MostWalkStepsWhereTheModelStatesNone;

        var stated = await mycelium.GetThingPropertyByPathAsync(settings.GetProperty("Id").GetGuid(), MostWalkSteps);
        return stated?.Value is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var most) && most >= 1
            ? most
            : MostWalkStepsWhereTheModelStatesNone;
    }
}
