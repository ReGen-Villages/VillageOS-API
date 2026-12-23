using System.Text.Json;
using vos.PlatformClient;

namespace vos.Hypha.Registry;

public static class AssistantSettings
{
    // The version 5 identifier of the word assistantSettings, so every model declares the same role Thing.
    public static readonly Guid Role = new("65f0df0c-c5bb-5c77-97e4-6d8b511fa211");

    public const string MostWalkSteps = "mostWalkSteps";

    public const int MostWalkStepsWhereTheModelStatesNone = 99;

    public const string MostBytesHandedToAView = "mostBytesHandedToAView";

    public const int MostBytesHandedToAViewWhereTheModelStatesNone = 1_048_576;

    public static Task<int> MostWalkStepsAsync(MyceliumClient mycelium) =>
        MostStatedAsync(mycelium, MostWalkSteps, MostWalkStepsWhereTheModelStatesNone);

    public static Task<int> MostBytesHandedToAViewAsync(MyceliumClient mycelium) =>
        MostStatedAsync(mycelium, MostBytesHandedToAView, MostBytesHandedToAViewWhereTheModelStatesNone);

    private static async Task<int> MostStatedAsync(MyceliumClient mycelium, string property, int whereNoneIsStated)
    {
        if (await mycelium.GetThingBoundByAsync(Role) is not { } settings)
            return whereNoneIsStated;

        var stated = await mycelium.GetThingPropertyByPathAsync(settings.GetProperty("Id").GetGuid(), property);
        return stated?.Value is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var most) && most >= 1
            ? most
            : whereNoneIsStated;
    }
}
