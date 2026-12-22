using System.Text.Json;
using vos.Service.Intake.Models;

namespace vos.Service.Intake.Services;

public sealed record ReadingBesideItsNames(
    IReadOnlyList<JsonElement> Things, IReadOnlyList<JsonElement> Relationships, AnsweredNames Names);

public static class InputNames
{
    public static ReadingBesideItsNames SetApart(
        JsonElement snapshot, string specification, List<JsonElement> things, List<JsonElement> relationships) =>
        new(things, relationships, new AnsweredNames([], []));
}
